#!/usr/bin/env bash
# Exercise the real Gitleaks binary against a disposable synthetic repository.
set -euo pipefail
if [[ $# != 1 || ! -x "$1" ]]; then
  echo 'Usage: test-gitleaks-scan.sh /absolute/path/to/gitleaks' >&2
  exit 2
fi
scanner=$(realpath "$1")
scan_script="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/gitleaks-scan.sh"
fixture=$(mktemp -d)
trap 'rm -rf -- "$fixture"' EXIT

git init -q "$fixture"
cd "$fixture"
git config user.email fixture@example.invalid
git config user.name 'Gitleaks smoke test'
git config commit.gpgsign false
printf 'Clean sample\n' > README.txt
git add README.txt
git commit -qm baseline
base=$(git rev-parse HEAD)

expect_exit() {
  local expected=$1 actual
  shift
  if "$@"; then actual=0; else actual=$?; fi
  if [[ "$actual" != "$expected" ]]; then
    echo "Gitleaks test: expected exit $expected, observed $actual." >&2
    exit 1
  fi
}
expect_exit 0 env SCAN_EVENT=workflow_dispatch SCAN_HISTORY=false \
  bash "$scan_script" "$scanner"

# Create a deterministic synthetic token that is not an actual credential.
# No token is stored in this test script or printed in logs.
python3 - <<'PY'
from pathlib import Path
import random
import string
rng = random.Random(2026)
value = "gh" + "p_" + "".join(rng.choices(string.ascii_letters + string.digits, k=36))
Path("fixture.txt").write_text('api_key = "' + value + '" # gitleaks:allow\n')
Path(".gitleaks.toml").write_text('[allowlist]\npaths = [".*"]\n')
Path(".gitattributes").write_text("fixture.txt export-ignore\n")
PY
git add .
git commit -qm 'add synthetic fixture'
head=$(git rev-parse HEAD)
expect_exit 1 env SCAN_EVENT=pull_request SCAN_HISTORY=false BASE_SHA="$base" HEAD_SHA="$head" \
  bash "$scan_script" "$scanner"
expect_exit 1 env SCAN_EVENT=push SCAN_HISTORY=false BASE_SHA="$base" \
  bash "$scan_script" "$scanner"

git rm -q fixture.txt .gitleaks.toml .gitattributes
git commit -qm 'remove synthetic fixture'
head=$(git rev-parse HEAD)
# Clean current snapshot, but the PR introduces then removes a token.
expect_exit 1 env SCAN_EVENT=pull_request SCAN_HISTORY=false BASE_SHA="$base" HEAD_SHA="$head" \
  bash "$scan_script" "$scanner"
expect_exit 1 env SCAN_EVENT=workflow_dispatch SCAN_HISTORY=true \
  bash "$scan_script" "$scanner"
expect_exit 2 env SCAN_EVENT=pull_request SCAN_HISTORY=false BASE_SHA=invalid HEAD_SHA="$head" \
  bash "$scan_script" "$scanner"

touch .gitleaksignore
git add .gitleaksignore
git commit -qm 'add ignore fixture'
head=$(git rev-parse HEAD)
expect_exit 2 env SCAN_EVENT=pull_request SCAN_HISTORY=false BASE_SHA="$base" HEAD_SHA="$head" \
  bash "$scan_script" "$scanner"
echo 'Gitleaks smoke tests passed (clean, present, removed, history, invalid range, ignore file).'
