#!/usr/bin/env bash
# Scan the tracked checkout and introduced commits without allowing PR-controlled
# ignore files or inline gitleaks:allow comments to hide findings.
set -euo pipefail

if [[ $# != 1 || ! -x "$1" ]]; then
  echo 'Usage: gitleaks-scan.sh /absolute/path/to/gitleaks' >&2
  exit 2
fi
scanner=$(realpath "$1")
cd "$(git rev-parse --show-toplevel)"
export GIT_TERMINAL_PROMPT=0
# Gitleaks also loads the source directory's .gitleaksignore even if an
# explicit ignore path is supplied. Reject such a file instead of allowing
# it to disable findings in an unreviewed change.
if [[ -e .gitleaksignore || -L .gitleaksignore ]]; then
  echo 'A root .gitleaksignore is not permitted by this gate; review findings privately.' >&2
  exit 2
fi

tmp=$(mktemp -d)
trap 'rm -rf -- "$tmp"' EXIT
mkdir "$tmp/snapshot"
# checkout-index includes tracked files marked export-ignore in .gitattributes.
# It does not copy .git, untracked dependencies, or local credentials.
git checkout-index --all --prefix="$tmp/snapshot/"
if [[ -e "$tmp/snapshot/.gitleaksignore" || -L "$tmp/snapshot/.gitleaksignore" ]]; then
  echo 'A tracked root .gitleaksignore is not permitted by this gate.' >&2
  exit 2
fi
printf '[extend]\nuseDefault = true\n' > "$tmp/config.toml"
: > "$tmp/.gitleaksignore"

common=(
  --config "$tmp/config.toml"
  --gitleaks-ignore-path "$tmp/.gitleaksignore"
  --ignore-gitleaks-allow
  --redact=100
  --no-banner
  --no-color
  --exit-code 1
)

# No raw findings or reports are published in public CI logs/artifacts.
# Run locally in a controlled environment to inspect a finding.
scan_status=0
"$scanner" dir "$tmp/snapshot" "${common[@]}" || scan_status=1

head=$(git rev-parse HEAD)
base=${BASE_SHA:-}
event=${SCAN_EVENT:-}
if [[ ${SCAN_HISTORY:-false} == true ]]; then
  # Explicit historical audit (manual). All fetched refs, not just HEAD.
  log_opts='--all'
elif [[ $event == pull_request ]]; then
  head=${HEAD_SHA:-}
  # GitHub supplies 40-hex SHAs; validate before using them as log options.
  if [[ ! $base =~ ^[0-9a-f]{40}$ || ! $head =~ ^[0-9a-f]{40}$ ]] ||
     ! git cat-file -e "$base^{commit}" || ! git cat-file -e "$head^{commit}"; then
    echo 'PR commit range could not be verified; refusing an incomplete scan.' >&2
    exit 2
  fi
  log_opts="$base..$head"
elif [[ $event == push ]]; then
  if [[ ! $base =~ ^[0-9a-f]{40}$ ]]; then
    echo 'Push base SHA is missing or invalid; refusing an incomplete scan.' >&2
    exit 2
  fi
  if [[ $base == 0000000000000000000000000000000000000000 ]] ||
     ! git cat-file -e "$base^{commit}" 2>/dev/null; then
    # New branch / unavailable old force-push history: scan all commits
    # reachable from the current revision rather than silently skipping.
    log_opts="$head"
  else
    log_opts="$base..$head"
  fi
else
  # Manual normal check: include the last commit (or root commit).
  if git rev-parse --verify --quiet HEAD^ >/dev/null; then
    log_opts="HEAD^..$head"
  else
    log_opts="$head"
  fi
fi

# Include edits introduced by merge commits, not just non-merge commits.
"$scanner" git . --log-opts="--full-history --diff-merges=first-parent $log_opts" "${common[@]}" || scan_status=1
if [[ $scan_status != 0 ]]; then
  echo 'Secret scan reported findings or failed. Review privately; rotate any real exposed secret.' >&2
fi
exit "$scan_status"
