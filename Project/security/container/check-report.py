#!/usr/bin/env python3
"""Validate Trivy evidence, enforce gates, and strip image configuration from public artifacts."""

import argparse
import collections
import json
from pathlib import Path
import sys


def objects(value, label):
    if not isinstance(value, list) or not all(isinstance(v, dict) for v in value):
        raise ValueError(f"Invalid {label} array")
    return value


def results(report, image_id):
    if report.get("SchemaVersion") != 2 or not report.get("ArtifactName"):
        raise ValueError("Not a Trivy schema v2 report")
    metadata = report.get("Metadata") or {}
    if not isinstance(metadata, dict):
        raise ValueError("Invalid Metadata")
    if image_id and (
        report.get("ArtifactType") != "container_image" or metadata.get("ImageID") != image_id
    ):
        raise ValueError("Report does not match the selected local image")
    # Never publish raw image ENV or layer history, which could contain secrets.
    report["Metadata"] = {
        key: value for key, value in metadata.items() if key in ("OS", "ImageID", "RepoTags", "RepoDigests")
    }
    return objects(report.get("Results", []), "Results")


def findings(rows, field):
    return [
        finding
        for row in rows
        for finding in objects(row.get(field) or [], field)
    ]


def severities(items):
    allowed = {"CRITICAL", "HIGH", "MEDIUM", "LOW", "UNKNOWN"}
    counts = collections.Counter()
    for item in items:
        severity = item.get("Severity")
        if severity not in allowed:
            raise ValueError("Finding contains an invalid or missing severity")
        counts[severity] += 1
    return counts


def gate(report, mode, image_id=None):
    if mode == "sbom":
        if report.get("bomFormat") != "CycloneDX" or not objects(
            report.get("components", []), "components"
        ):
            raise ValueError("Expected a non-empty CycloneDX SBOM")
        return True, "CycloneDX inventory is non-empty"
    rows = results(report, image_id)
    if mode == "secret":
        count = len(findings(rows, "Secrets"))
        # Never disclose matching values or copy the report to public artifacts.
        return count == 0, f"Image secret scan: {count} findings"
    if mode == "vuln":
        packages = len(findings(rows, "Packages"))
        if not packages:
            raise ValueError("No package inventory found for the supported runtime image")
        counts = severities(findings(rows, "Vulnerabilities"))
        passed = not (counts["HIGH"] or counts["CRITICAL"])
    elif mode == "license":
        licenses = findings(rows, "Licenses")
        if not licenses:
            raise ValueError("No license evidence found; coverage must be reviewed")
        counts = severities(licenses)
        # CRITICAL represents Trivy's Forbidden class. Other obligations remain
        # visible for manual review, including OS GPL and unknown licenses.
        passed = not counts["CRITICAL"]
    else:
        raise ValueError("Invalid check mode")
    summary = ", ".join(
        f"{severity}: {counts[severity]}"
        for severity in ("CRITICAL", "HIGH", "MEDIUM", "LOW", "UNKNOWN")
    )
    return passed, f"{mode}: {summary}"


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("mode", choices=("vuln", "license", "sbom", "secret"))
    parser.add_argument("source", type=Path)
    parser.add_argument("--image-id")
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    if args.mode == "secret" and args.output:
        parser.error("A secret scan must never write public evidence")
    try:
        report = json.loads(args.source.read_text(encoding="utf-8"))
        if not isinstance(report, dict):
            raise ValueError("Report is not an object")
        passed, summary = gate(report, args.mode, args.image_id)
        if args.output:
            args.output.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(summary)
        if not passed:
            print("Security policy gate failed", file=sys.stderr)
        return 0 if passed else 1
    except (OSError, ValueError, TypeError) as exc:
        print(f"Scan evidence missing or invalid: {exc}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main())
