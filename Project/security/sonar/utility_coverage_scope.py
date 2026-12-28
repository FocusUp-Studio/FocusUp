"""Validate literal coverage-only exclusions for the executed utility test inventory."""

from pathlib import Path, PurePosixPath
import re


def inventory(raw: bytes) -> list[str]:
    """Read the exact NUL-delimited inventory produced by git ls-files -z."""
    if not raw or not raw.endswith(b"\0"):
        raise ValueError("Missing or malformed Git utility inventory.")
    paths = raw[:-1].decode("utf-8").split("\0")
    if len(paths) != len(set(paths)) or any(not path for path in paths):
        raise ValueError("Duplicate or empty Git utility path.")
    return paths


def partition(root, tracked, sources, tests, *, node):
    expected_sources = set()
    expected_tests = set()
    for name in tracked:
        path = PurePosixPath(name)
        # Sonar accepts comma-delimited wildcard patterns. Require literal,
        # canonical repository paths: no comma, wildcard, whitespace or escape.
        if (not re.fullmatch(r"[A-Za-z0-9_./-]+", name) or name != path.as_posix()
                or path.is_absolute() or ".." in path.parts):
            raise ValueError("Utility path cannot be used as a literal coverage pattern.")
        if node:
            if not name.startswith("Project/Frontend/focusUp/scripts/") or path.suffix != ".mjs":
                raise ValueError("Unexpected Node utility path.")
            is_test = path.name.endswith(".test.mjs")
        else:
            if not name.startswith((".github/scripts/", "Project/security/")) or path.suffix != ".py":
                raise ValueError("Unexpected Python utility path.")
            is_test = path.name.startswith("test_")
        local = root / name
        if not local.is_file() or local.resolve() != local:
            raise ValueError("Utility path does not identify a regular repository file.")
        (expected_tests if is_test else expected_sources).add(name)
    if (not expected_sources or not expected_tests
            or len(sources) != len(set(sources)) or len(tests) != len(set(tests))
            or set(sources) != expected_sources or set(tests) != expected_tests):
        raise ValueError("Executed utility source/test partition differs from Git.")
    return expected_tests


def test_only_exclusions(root: Path, python_inventory: bytes, node_inventory: bytes,
                         python_sources, python_tests, node_sources, node_tests) -> str:
    """Return literal test paths only; never source, directories or glob patterns."""
    root = root.resolve()
    tests = partition(root, inventory(python_inventory), python_sources, python_tests, node=False)
    tests |= partition(root, inventory(node_inventory), node_sources, node_tests, node=True)
    return ",".join(sorted(tests))
