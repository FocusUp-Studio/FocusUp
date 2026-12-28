#!/usr/bin/env python3
"""Evaluate application-wide, critical and changed-code coverage without rounding.

Vitest LCOV and Coverlet OpenCover are the source of truth. This gate also
checks report completeness against tracked source files, avoiding accidental
coverage inflation if a production file is omitted from instrumentation.
"""

from __future__ import annotations

import argparse
import collections
import dataclasses
import hashlib
import json
import os
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path


class CoverageError(ValueError):
    """Coverage evidence is incomplete or invalid."""


@dataclasses.dataclass
class Count:
    covered: int = 0
    total: int = 0

    def add(self, covered: int, total: int) -> None:
        if not 0 <= covered <= total:
            raise CoverageError("Invalid covered/total count")
        self.covered += covered
        self.total += total


@dataclasses.dataclass
class Metrics:
    lines: Count = dataclasses.field(default_factory=Count)
    branches: Count = dataclasses.field(default_factory=Count)

    def add(self, other: Metrics) -> None:
        self.lines.add(other.lines.covered, other.lines.total)
        self.branches.add(other.branches.covered, other.branches.total)


@dataclasses.dataclass
class FileCoverage:
    lines: dict[int, bool] = dataclasses.field(default_factory=dict)
    branches: list[tuple[int, bool]] = dataclasses.field(default_factory=list)
    metrics: Metrics = dataclasses.field(default_factory=Metrics)

    def add_point(self, line: int, hit: bool) -> None:
        if line <= 0:
            raise CoverageError("Invalid executable line")
        self.lines[line] = self.lines.get(line, False) or hit

    def changed_metrics(self, changed: set[int]) -> Metrics:
        lines = [hit for line, hit in self.lines.items() if line in changed]
        branches = [hit for line, hit in self.branches if line in changed]
        return Metrics(Count(sum(lines), len(lines)), Count(sum(branches), len(branches)))


def git(root: Path, *args: str) -> str:
    try:
        return subprocess.check_output(["git", "-C", str(root), *args], text=True)
    except subprocess.CalledProcessError as exc:
        raise CoverageError(f"Git command failed: {args[0]}") from exc


def source_path(name: str, source_root: Path, relative_to: Path) -> str:
    path = Path(name.replace("\\", "/"))
    if not path.is_absolute():
        path = relative_to / path
    try:
        return path.resolve().relative_to(source_root.resolve()).as_posix()
    except ValueError as exc:
        raise CoverageError("Report contains a source outside the application root") from exc


def parse_lcov(report: Path, source_root: Path) -> dict[str, FileCoverage]:
    files: dict[str, FileCoverage] = {}
    current: FileCoverage | None = None
    counts: dict[str, int] = {}
    seen_branches: set[tuple[str, str, str]] = set()
    for raw in report.read_text(encoding="utf-8").splitlines():
        if raw.startswith("SF:"):
            if current is not None:
                raise CoverageError("Unfinished LCOV record")
            name = source_path(raw[3:], source_root, source_root.parent)
            if name in files:
                raise CoverageError("Duplicate LCOV source record")
            current = files[name] = FileCoverage()
            counts = {}
            seen_branches = set()
        elif raw == "end_of_record":
            if current is None:
                raise CoverageError("LCOV record missing source")
            current.metrics = current.changed_metrics(set(current.lines) | {line for line, hit in current.branches})
            expected = {
                "LF": current.metrics.lines.total,
                "LH": current.metrics.lines.covered,
                "BRF": current.metrics.branches.total,
                "BRH": current.metrics.branches.covered,
            }
            if counts != expected:
                raise CoverageError("LCOV summary and mapped points differ")
            current = None
        elif current is not None and raw.startswith("DA:"):
            line, hits, *_ = raw[3:].split(",")
            if int(line) in current.lines or int(hits) < 0:
                raise CoverageError("Invalid or duplicate LCOV line")
            current.add_point(int(line), int(hits) > 0)
        elif current is not None and raw.startswith("BRDA:"):
            line, block, branch, hits = raw[5:].split(",")
            key = (line, block, branch)
            if key in seen_branches or int(line) <= 0 or (hits != "-" and int(hits) < 0):
                raise CoverageError("Invalid or duplicate LCOV branch")
            seen_branches.add(key)
            current.branches.append((int(line), hits != "-" and int(hits) > 0))
        elif current is not None and raw[:2] in {"LF", "LH"} and raw[2:3] == ":":
            if raw[:2] in counts:
                raise CoverageError("Duplicate LCOV summary")
            counts[raw[:2]] = int(raw[3:])
        elif current is not None and raw[:3] in {"BRF", "BRH"} and raw[3:4] == ":":
            if raw[:3] in counts:
                raise CoverageError("Duplicate LCOV summary")
            counts[raw[:3]] = int(raw[4:])
    if not files or current is not None:
        raise CoverageError("Missing or unfinished LCOV report")
    return files


def summary_metrics(summary: ET.Element | None) -> Metrics:
    if summary is None:
        raise CoverageError("Missing OpenCover summary")
    return Metrics(
        Count(int(summary.attrib["visitedSequencePoints"]), int(summary.attrib["numSequencePoints"])),
        Count(int(summary.attrib["visitedBranchPoints"]), int(summary.attrib["numBranchPoints"])),
    )


def parse_opencover(report: Path, source_root: Path) -> dict[str, FileCoverage]:
    root = ET.parse(report).getroot()
    modules = root.findall("./Modules/Module")
    if root.tag != "CoverageSession" or len(modules) != 1 or modules[0].findtext("ModuleName") != "FocusUp":
        raise CoverageError("Expected exactly the FocusUp production assembly")
    module = modules[0]
    ids: dict[str, str] = {}
    files: dict[str, FileCoverage] = {}
    for file in module.findall("./Files/File"):
        name = source_path(file.attrib["fullPath"], source_root, source_root)
        if name.startswith(("obj/", "bin/")):
            raise CoverageError("Generated build file unexpectedly present; check collector settings")
        uid = file.attrib["uid"]
        if uid in ids or name in files:
            raise CoverageError("Duplicate OpenCover source")
        ids[uid] = name
        files[name] = FileCoverage()
    if not files:
        raise CoverageError("Empty OpenCover report")

    classes = module.findall("./Classes/Class")
    class_files: dict[str, set[str]] = {}
    for cls in classes:
        name = cls.findtext("FullName")
        if not name:
            raise CoverageError("Class name missing in OpenCover")
        points = cls.findall(".//SequencePoint") + cls.findall(".//BranchPoint")
        class_files[name] = {ids[point.attrib["fileid"]] for point in points}

    for cls in classes:
        name = cls.findtext("FullName") or ""
        sequence = cls.findall(".//SequencePoint")
        branches = cls.findall(".//BranchPoint")
        cls_metrics = summary_metrics(cls.find("Summary"))
        mapped: dict[str, Metrics] = collections.defaultdict(Metrics)
        for point in sequence:
            file = ids[point.attrib["fileid"]]
            line, visits = int(point.attrib["sl"]), int(point.attrib["vc"])
            if visits < 0:
                raise CoverageError("Negative sequence point visits")
            hit = visits > 0
            files[file].add_point(line, hit)
            mapped[file].lines.add(int(hit), 1)
        for point in branches:
            file = ids[point.attrib["fileid"]]
            line, visits = int(point.attrib["sl"]), int(point.attrib["vc"])
            if visits < 0 or line <= 0:
                raise CoverageError("Invalid branch point")
            hit = visits > 0
            files[file].branches.append((line, hit))
            mapped[file].branches.add(int(hit), 1)

        candidates = class_files[name]
        if not candidates:
            # Coverlet sometimes reports hidden compiler branch counts without
            # individual points, e.g. an async state machine nested in Program.
            # Attribute to an unambiguous enclosing source class, never drop them.
            parent = name
            while "/" in parent and not candidates:
                parent = parent.rsplit("/", 1)[0]
                candidates = class_files.get(parent, set())

        if len(candidates) == 1:
            files[next(iter(candidates))].metrics.add(cls_metrics)
        else:
            # For partial classes across files the mapped counts must exactly
            # account for the class summary; otherwise scope is ambiguous.
            total = Metrics()
            for metric in mapped.values():
                total.add(metric)
            if total != cls_metrics:
                raise CoverageError("Cannot attribute all class coverage to source files")
            for file, metric in mapped.items():
                files[file].metrics.add(metric)

    if aggregate(files.values()) != summary_metrics(root.find("Summary")):
        raise CoverageError("OpenCover file and report totals differ")
    return files


def aggregate(files) -> Metrics:
    total = Metrics()
    for file in files:
        total.add(file.metrics)
    return total


def production_sources(root: Path, layer: str, policy: dict) -> set[str]:
    folder = root / policy["source_root"]
    relative = folder.relative_to(root).as_posix()
    paths = git(root, "ls-files", "-z", "--", relative).split("\0")
    found = set()
    for raw in paths:
        if not raw:
            continue
        name = (root / raw).relative_to(folder).as_posix()
        suffix = Path(name).suffix
        if layer == "frontend":
            if suffix not in {".ts", ".tsx", ".js", ".jsx", ".vue"}:
                continue
            if name.startswith("__tests__/") or re.search(r"\.(spec|test)\.", name) or name.endswith(".d.ts"):
                continue
        elif suffix != ".cs" or name.startswith(("obj/", "bin/")):
            continue
        found.add(name)
    if not found:
        raise CoverageError("No tracked application sources")
    return found


def verify_scope(
    root: Path, policy: dict, expected: set[str], measured: set[str]
) -> list[str]:
    extra = measured - expected
    if extra:
        raise CoverageError("Report contains unexpected source files")
    declarations = policy.get("unmeasurable_declarations", {})
    omitted = []
    for name in sorted(expected - measured):
        # These exact enum/interface-only files produce no sequence points.
        # A modified declaration requires review; no new unmeasured code is
        # automatically accepted. If it emits code it must be in the report.
        expected_hash = declarations.get(name)
        file = root / policy["source_root"] / name
        if not expected_hash or hashlib.sha256(file.read_bytes()).hexdigest() != expected_hash:
            raise CoverageError(f"Tracked source missing from coverage: {name}")
        omitted.append(name)
    return omitted


HUNK = re.compile(r"^@@ -[0-9]+(?:,[0-9]+)? \+([0-9]+)(?:,([0-9]+))? @@")


def changed_lines(root: Path, base: str, head: str, source: str) -> set[int]:
    diff = git(root, "diff", "--no-ext-diff", "--no-color", "--no-renames", "--unified=0", base, head, "--", source)
    lines = set()
    for line in diff.splitlines():
        match = HUNK.match(line)
        if match:
            start = int(match.group(1))
            count = int(match.group(2) or "1")
            lines.update(range(start, start + count))
    return lines


def comparison_base(root: Path, base: str | None, head: str) -> str:
    if not base or re.fullmatch(r"0{40}|0{64}", base):
        if base:
            # First push: compare against the empty tree, so all executable
            # tracked source is new.
            return git(root, "hash-object", "-t", "tree", os.devnull).strip()
        try:
            return subprocess.check_output(
                ["git", "-C", str(root), "rev-parse", "--verify", f"{head}^"],
                text=True,
                stderr=subprocess.DEVNULL,
            ).strip()
        except subprocess.CalledProcessError:
            return git(root, "hash-object", "-t", "tree", os.devnull).strip()
    if not re.fullmatch(r"[a-f0-9]{40}|[a-f0-9]{64}", base):
        raise CoverageError("Invalid comparison base SHA")
    return git(root, "rev-parse", "--verify", f"{base}^{{commit}}").strip()


def metric_result(count: Count, required: int, allow_empty: bool) -> dict:
    if not 0 <= count.covered <= count.total:
        raise CoverageError("Invalid coverage total")
    percentage = 100 * count.covered / count.total if count.total else None
    return {
        "covered": count.covered,
        "total": count.total,
        "percentage": percentage,
        "required": required,
        "status": (
            "N/A" if not count.total and allow_empty else
            "pass" if count.total and count.covered * 100 >= required * count.total else
            "fail"
        ),
    }


def gate(root: Path, layer: str, report: Path, base: str | None) -> dict:
    policy = json.loads(Path(__file__).with_name("policy.json").read_text())[layer]
    source_root = root / policy["source_root"]
    files = parse_lcov(report, source_root) if layer == "frontend" else parse_opencover(report, source_root)
    expected = production_sources(root, layer, policy)
    omitted = verify_scope(root, policy, expected, set(files))
    missing_critical = set(policy["critical_files"]) - expected
    if missing_critical:
        raise CoverageError("Critical scope contains nonexistent source files")

    critical_names = {
        name for name in expected
        if name in policy["critical_files"]
        or any(name.startswith(directory) for directory in policy["critical_directories"])
    }
    critical = aggregate(files[name] for name in critical_names if name in files)
    head = git(root, "rev-parse", "--verify", "HEAD").strip()
    compare = comparison_base(root, base, head)
    changed = Metrics()
    changed_files = []
    for name in sorted(files):
        lines = changed_lines(root, compare, head, f'{policy["source_root"]}/{name}')
        if not lines:
            continue
        counts = files[name].changed_metrics(lines)
        changed.add(counts)
        changed_files.append({"file": name, "lines": dataclasses.asdict(counts.lines), "branches": dataclasses.asdict(counts.branches)})
    found = {"overall": aggregate(files.values()), "critical": critical, "changed": changed}
    result = {
        "layer": layer,
        "head": head,
        "base": compare,
        "files": len(expected),
        "measured_files": len(files),
        "unmeasurable_declarations": omitted,
        "critical_files": sorted(critical_names),
        "changed_files": changed_files,
        "gates": {},
    }
    for group, counts in found.items():
        result["gates"][group] = {
            metric: metric_result(getattr(counts, metric), policy[group][metric], group == "changed")
            for metric in ("lines", "branches")
        }
    result["passed"] = all(
        measurement["status"] != "fail"
        for section in result["gates"].values()
        for measurement in section.values()
    )
    return result


def markdown(result: dict) -> str:
    rows = [
        f"## {result['layer'].capitalize()} coverage gate",
        "",
        f"Source files: {result['files']} tracked; {result['measured_files']} represented in the report.",
        "",
        "| Scope | Metric | Covered / total | Actual | Minimum | Gate |",
        "|---|---|---:|---:|---:|---|",
    ]
    for scope, metrics in result["gates"].items():
        for metric, m in metrics.items():
            actual = "N/A" if m["percentage"] is None else f'{m["percentage"]:.2f}%'
            rows.append(
                f"| {scope} | {metric} | {m['covered']}/{m['total']} | {actual} | "
                f"{m['required']}% | {m['status']} |"
            )
    return "\n".join(rows) + "\n"


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("layer", choices=["frontend", "backend"])
    parser.add_argument("--report", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--base", default=os.environ.get("COVERAGE_BASE_SHA"))
    args = parser.parse_args()
    root = Path(git(Path.cwd(), "rev-parse", "--show-toplevel").strip())
    try:
        result = gate(root, args.layer, args.report, args.base)
    except (CoverageError, ET.ParseError, OSError, KeyError, ValueError, TypeError) as exc:
        print(f"Coverage gate could not evaluate the evidence: {type(exc).__name__}: {exc}", file=sys.stderr)
        return 2
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, indent=2) + "\n")
    summary = markdown(result)
    print(summary)
    if os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(os.environ["GITHUB_STEP_SUMMARY"], "a", encoding="utf-8") as file:
            file.write(summary)
    return 0 if result["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
