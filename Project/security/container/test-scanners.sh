#!/usr/bin/env bash
# Test orchestration with local fake Docker/Trivy commands. No network, no registry.
set -Eeuo pipefail
script_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
root=$(cd "$script_dir/../../.." && pwd)
cd "$root"
tmp=$(mktemp -d)
trap 'rm -rf -- "$tmp"' EXIT
mkdir -p "$tmp/bin"
export MOCK_LOG="$tmp/commands.log" MOCK_IMAGE_ID="sha256:$(printf 'a%.0s' {1..64})"
export PATH="$tmp/bin:$PATH"
cat > "$tmp/bin/docker" <<'MOCK'
#!/usr/bin/env bash
set -eu
printf '%s\n' "$*" >> "$MOCK_LOG"
if [[ "$*" == "image inspect "* ]]; then printf '%s\n' "$MOCK_IMAGE_ID"; fi
MOCK
cat > "$tmp/bin/trivy" <<'MOCK'
#!/usr/bin/env python3
import json
import os
import sys
from pathlib import Path
args = sys.argv[1:]
with open(os.environ["MOCK_LOG"], "a") as log:
    log.write(" ".join(args) + "\n")
output = Path(args[args.index("--output") + 1])
fmt = args[args.index("--format") + 1]
scanner = args[args.index("--scanners") + 1] if "--scanners" in args else None
mode = os.getenv("MOCK_FAILURE")
if scanner == "vuln" and mode == "scanner":
    sys.exit(1)
if fmt == "cyclonedx":
    report = {"bomFormat": "CycloneDX", "components": [{"name": "test-package"}]}
else:
    result = {"Packages": [{"Name": "test-package"}]}
    report = {"SchemaVersion": 2, "ArtifactName": "mock-image", "Results": [result],
              "ArtifactType": "container_image",
              "Metadata": {"ImageID": os.environ["MOCK_IMAGE_ID"],
                           "ImageConfig": {"Env": ["fixture-secret-not-real"]}}}
    if scanner == "vuln" and mode == "vuln":
        result["Vulnerabilities"] = [{"Severity": "HIGH", "FixedVersion": ""}]
    if scanner == "license":
        result["Licenses"] = [{"Severity": "CRITICAL" if mode == "license" else "LOW"}]
    if scanner == "secret" and mode == "secret":
        result["Secrets"] = [{"Match": "fixture-secret-not-real", "Severity": "HIGH"}]
output.write_text(json.dumps(report), encoding="utf-8")
if scanner == "secret" and mode == "secret":
    sys.exit(1)
MOCK
chmod +x "$tmp/bin/docker" "$tmp/bin/trivy"
export GITHUB_SHA
GITHUB_SHA=$(git rev-parse HEAD)
export FOCUSUP_PUBLIC_API_URL=https://focusup-api.up.railway.app
for candidate in backend-railway backend-compose frontend; do
    "$script_dir/build-image.sh" "$candidate" "fixture:$candidate"
done
grep -q -- '--target production --file Project/Backend/FocusUp/Dockerfile.railway Project' "$MOCK_LOG"
grep -q -- '--target production --file Project/Backend/FocusUp/Dockerfile Project/Backend/FocusUp' "$MOCK_LOG"
grep -q -- '--build-arg VITE_API_URL=https://focusup-api.up.railway.app --file Project/Frontend/focusUp/Dockerfile' "$MOCK_LOG"
if FOCUSUP_PUBLIC_API_URL=https://wrong.example "$script_dir/build-image.sh" frontend fixture:invalid; then
    echo 'Mismatched frontend origin should have been rejected' >&2
    exit 1
fi
"$script_dir/scan-image.sh" fixture:frontend "$tmp/success"
for mode in vuln license secret scanner; do
  if MOCK_FAILURE=$mode "$script_dir/scan-image.sh" fixture:frontend "$tmp/$mode"; then
    echo "Expected gate failure: $mode" >&2
    exit 1
  fi
  [[ -f "$tmp/$mode/sbom.cdx.json" ]]
done
for dir in success vuln license secret scanner; do
  if grep -R -q 'fixture-secret-not-real' "$tmp/$dir"; then
    echo "Raw secret leaked to an artifact: $dir" >&2
    exit 1
  fi
done
grep -q -- '--image-src docker' "$MOCK_LOG"
grep -q -- '--image-config-scanners secret' "$MOCK_LOG"
grep -q -- '--exit-on-eol 1' "$MOCK_LOG"
[[ ! -e "$tmp/secret/secrets.json" ]]
if GITHUB_REF=refs/pull/2/merge GITHUB_EVENT_NAME=pull_request GITHUB_REPOSITORY=FocusUp-Studio/FocusUp ENABLE_SIGNED_IMAGES=true "$script_dir/publish-sign.sh"; then
    echo 'Pull-request signing should have been rejected' >&2
    exit 1
fi
if GITHUB_REF=refs/heads/main GITHUB_EVENT_NAME=workflow_dispatch GITHUB_REPOSITORY=FocusUp-Studio/FocusUp ENABLE_SIGNED_IMAGES=false "$script_dir/publish-sign.sh"; then
    echo 'Signing without explicit enablement should have been rejected' >&2
    exit 1
fi
echo 'PASS: image selection, no PR publication, policy gates and sanitized artifacts'
