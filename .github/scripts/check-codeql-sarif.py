#!/usr/bin/env python3
"""Fail closed on missing/malformed CodeQL SARIF or high/critical findings.

CodeQL analysis uploads results, but an uploaded result alone does not gate a
deployment. The gate evaluates all findings on the scanned revision, including
existing findings, and does not log source snippets, messages or credentials.
"""

import json
import math
import sys
from pathlib import Path


class InvalidSarif(ValueError):
    """Scanner output is missing or cannot be evaluated safely."""


def _dict(value):
    if not isinstance(value, dict):
        raise InvalidSarif("Expected a SARIF object.")
    return value


def _list(value):
    if not isinstance(value, list):
        raise InvalidSarif("Expected a SARIF list.")
    return value


def _severity(value):
    if isinstance(value, bool):
        raise InvalidSarif("Invalid severity.")
    try:
        number = float(value)
    except (TypeError, ValueError) as exc:
        raise InvalidSarif("Invalid severity.") from exc
    if not math.isfinite(number) or not 0 <= number <= 10:
        raise InvalidSarif("Invalid severity.")
    return number


def evaluate(sarif):
    """Return result count and blocking count for one SARIF document."""
    if _dict(sarif).get("version") != "2.1.0":
        raise InvalidSarif("Unsupported SARIF version.")
    runs = _list(sarif.get("runs"))
    if not runs:
        raise InvalidSarif("No SARIF runs.")
    results = blocked = 0
    for run in runs:
        run = _dict(run)
        tool = _dict(run.get("tool"))
        driver = _dict(tool.get("driver"))
        name = driver.get("name")
        if not isinstance(name, str) or "CodeQL" not in name:
            raise InvalidSarif("Not a CodeQL report.")
        # Inspect driver + tool extensions because query descriptors can occur
        # in either location; map rule IDs independently of list order.
        rules = {}
        for component in [driver] + _list(tool.get("extensions", [])):
            for descriptor in _list(_dict(component).get("rules", [])):
                descriptor = _dict(descriptor)
                rule_id = descriptor.get("id")
                if not isinstance(rule_id, str) or not rule_id:
                    raise InvalidSarif("Missing rule identifier.")
                properties = _dict(descriptor.get("properties", {}))
                tags = _list(properties.get("tags", []))
                security = "security" in tags or any(
                    isinstance(tag, str) and tag.startswith("external/cwe/")
                    for tag in tags
                )
                raw = properties.get("security-severity")
                severity = _severity(raw) if raw is not None else None
                default_level = _dict(descriptor.get("defaultConfiguration", {})).get("level")
                info = (security, severity, default_level)
                if rule_id in rules and rules[rule_id] != info:
                    raise InvalidSarif("Ambiguous severity for a query.")
                rules[rule_id] = info

        for invocation in _list(run.get("invocations", [])):
            if _dict(invocation).get("executionSuccessful") is not True:
                raise InvalidSarif("CodeQL execution not successful.")

        for result in _list(run.get("results")):
            result = _dict(result)
            results += 1
            rule_id = result.get("ruleId")
            if not isinstance(rule_id, str) or rule_id not in rules:
                raise InvalidSarif("Finding has no known query descriptor.")
            security, severity, default_level = rules[rule_id]
            if security and severity is None:
                raise InvalidSarif("Security finding has no security severity.")
            if severity is not None and severity >= 7.0:
                blocked += 1
            # Also gate quality results explicitly labelled error, consistent
            # with GitHub's default 'Code scanning results' merge check.
            elif severity is None and result.get("level", default_level) == "error":
                blocked += 1
    return results, blocked


def evaluate_directory(path):
    directory = Path(path)
    files = sorted(directory.rglob("*.sarif"))
    if not files:
        raise InvalidSarif("No SARIF files produced.")
    total = blocked = 0
    for file in files:
        with file.open(encoding="utf-8") as stream:
            findings, failures = evaluate(json.load(stream))
        total += findings
        blocked += failures
    return total, blocked


def main(args):
    if len(args) != 1:
        print("Usage: check-codeql-sarif.py SARIF_DIRECTORY", file=sys.stderr)
        return 2
    try:
        findings, blocked = evaluate_directory(args[0])
    except (InvalidSarif, OSError, ValueError, TypeError) as exc:
        # Do not print untrusted JSON or error values from the source.
        print(f"CodeQL gate: invalid or missing report ({type(exc).__name__}).", file=sys.stderr)
        return 2
    print(f"CodeQL gate: {findings} findings; {blocked} high/critical or error findings.")
    return 1 if blocked else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
