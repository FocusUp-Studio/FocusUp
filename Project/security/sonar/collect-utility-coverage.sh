#!/usr/bin/env bash
# Execute genuine, offline policy/utility tests and record source-only coverage.
# Never run the tested deployment, scanner, registry or external service commands.
set -euo pipefail
umask 077
ROOT=$(git -C "$(dirname "$0")" rev-parse --show-toplevel)
cd "$ROOT"
OUT=${1:?Pass a fresh private output directory}
[[ "$OUT" == /* ]] || { echo 'Utility coverage requires an absolute output directory.' >&2; exit 2; }
mkdir -m 700 "$OUT"
# Install the hash-verified pure-Python Coverage.py wheel in an isolated environment.
python3 -m venv "$OUT/python-env"
PY="$OUT/python-env/bin/python"
"$PY" -m pip install --disable-pip-version-check --require-hashes --no-deps \
  -r Project/security/sonar/coverage-tools-requirements.txt
export COVERAGE_FILE="$OUT/.coverage"
export COVERAGE_RCFILE="$ROOT/Project/security/sonar/utility-coveragerc"

# Track the complete authored Python utility corpus, even files no test imports.
# Test directories are discovered separately to avoid collisions between modules
# such as check_report.py in otherwise independent tool suites.
git ls-files -z -- '.github/scripts/*.py' 'Project/security/**/*.py' > "$OUT/python-files"
python_sources=()
python_test_dirs=()
python_tests=()
while IFS= read -r -d '' path; do
  case "${path##*/}" in
    test_*.py)
      python_tests+=("$path")
      directory=${path%/*}
      found=false
      for previous in "${python_test_dirs[@]}"; do
        if [[ "$previous" == "$directory" ]]; then found=true; break; fi
      done
      if [[ "$found" == false ]]; then python_test_dirs+=("$directory"); fi
      ;;
    *) python_sources+=("$path");;
  esac
done < "$OUT/python-files"
(( ${#python_sources[@]} && ${#python_test_dirs[@]} )) || { echo 'Missing tracked Python source or tests.' >&2; exit 2; }
for suite in "${python_test_dirs[@]}"; do
  "$PY" -m coverage run --parallel-mode -m unittest discover -s "$suite" -p 'test_*.py'
done
"$PY" -m coverage combine
"$PY" -m coverage report "${python_sources[@]}"
"$PY" -m coverage xml -o "$OUT/python.xml" "${python_sources[@]}"

# Node 24 provides a genuine V8 LCOV reporter; no additional npm dependencies.
# Include even never-loaded production CLI files; never instrument test files.
git ls-files -z -- 'Project/Frontend/focusUp/scripts/*.mjs' > "$OUT/node-files"
node_sources=()
node_tests=()
node_include=()
while IFS= read -r -d '' path; do
  case "$path" in
    *.test.mjs) node_tests+=("$path");;
    *) node_sources+=("$path"); node_include+=("--test-coverage-include=$path");;
  esac
done < "$OUT/node-files"
(( ${#node_sources[@]} && ${#node_tests[@]} )) || { echo 'Missing tracked Node CLI source or tests.' >&2; exit 2; }
node --test --experimental-test-coverage --test-coverage-include-all \
  "${node_include[@]}" --test-reporter=spec --test-reporter-destination=stdout \
  --test-reporter=lcov --test-reporter-destination="$OUT/node.lcov" "${node_tests[@]}"

# Validate both instrumented source inventories against Git. In particular no
# test coverage is counted as application/tool coverage. The same checkout and
# repository-relative file paths are used by the SonarScanner.
"$PY" - "$ROOT" "$OUT" "${python_sources[@]}" -- "${python_tests[@]}" -- "${node_sources[@]}" -- "${node_tests[@]}" <<'PY'
from pathlib import Path
import sys
import xml.etree.ElementTree as ET

root, out = map(Path, sys.argv[1:3])
groups = [[]]
for argument in sys.argv[3:]:
    if argument == "--":
        groups.append([])
    else:
        groups[-1].append(argument)
python_sources, python_tests, node_sources, node_tests = groups
sys.path.insert(0, str(root / "Project/security/sonar"))
from utility_coverage_scope import test_only_exclusions

exclusions = test_only_exclusions(
    root, (out / "python-files").read_bytes(), (out / "node-files").read_bytes(),
    python_sources, python_tests, node_sources, node_tests,
)
python_sources = set(python_sources)
node_sources = set(node_sources)

def relative(value):
    path = Path(value)
    if not path.is_absolute():
        path = root / path
    path = path.resolve()
    if not path.is_relative_to(root) or not path.is_file():
        raise SystemExit("Unexpected coverage source path.")
    return path.relative_to(root).as_posix()

def verify(expected, observed, label):
    if len(observed) != len(set(observed)) or set(observed) != expected:
        raise SystemExit(f"{label} coverage source inventory differs from Git.")
    print(f"{label}: {len(expected)} tracked production utility files measured.")

tree = ET.parse(out / "python.xml")
classes = tree.findall(".//class")
verify(python_sources, [relative(item.attrib["filename"]) for item in classes], "Python")
# One unambiguous report root; preserve exact executable lines, hits and branches.
sources = tree.find("sources")
if sources is None:
    raise SystemExit("Python coverage is missing its source root.")
sources.clear()
ET.SubElement(sources, "source").text = str(root)
for item in classes:
    item.attrib["filename"] = relative(item.attrib["filename"])
tree.write(out / "python.xml", encoding="utf-8", xml_declaration=True)

lines = (out / "node.lcov").read_text().splitlines(keepends=True)
verify(node_sources, [relative(line[3:].strip()) for line in lines if line.startswith("SF:")], "Node CLI")
# Native LCOV counters are not changed; normalize only source paths.
(out / "node.lcov").write_text("".join(
    f"SF:{relative(line[3:].strip())}\n" if line.startswith("SF:") else line
    for line in lines
))
# Store only literal, verified test paths in a separate coverage-only property.
# Every productive utility still has an actual report entry.
(out / "test-coverage-exclusions.txt").write_text(exclusions + "\n")
print(f"Coverage-only utility exclusions: {len(exclusions.split(','))} tracked test files.")
PY
