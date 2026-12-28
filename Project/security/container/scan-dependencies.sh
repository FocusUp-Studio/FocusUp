#!/usr/bin/env bash
# Complement runtime SBOMs: frontend JavaScript is bundled and NuGet license
# declarations do not necessarily survive into an ASP.NET runtime image.
set -Eeuo pipefail
if [[ $# -ne 1 ]]; then echo 'Usage: scan-dependencies.sh <report-dir>' >&2; exit 2; fi
out=$1
script_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
repo_root=$(cd "$script_dir/../../.." && pwd)
mkdir -p "$out"
out=$(cd "$out" && pwd)
tmp=$(mktemp -d)
trap 'rm -rf -- "$tmp"' EXIT
cd "$repo_root"
# The temporary lock is evidence for this scan, not a committed lockfile or a
# claim that a separate restore is byte-for-byte identical to a runtime image.
export NUGET_PACKAGES="$tmp/nuget-packages"
backend=Project/Backend/FocusUp
frontend=Project/Frontend/focusUp
mkdir -p "$tmp/backend" "$tmp/backend-obj"
dotnet restore "$backend/FocusUp.csproj" --use-lock-file \
  --lock-file-path "$tmp/backend/packages.lock.json" \
  -p:BaseIntermediateOutputPath="$tmp/backend-obj/"
cp "$tmp/backend/packages.lock.json" "$out/backend-packages.lock.json"
status=0
printf "{}\n" > "$tmp/trivy.yaml"
for kind in frontend backend; do
  if [[ "$kind" == frontend ]]; then source=$frontend; else source="$tmp/backend"; fi
  args=(--config "$tmp/trivy.yaml" --ignorefile /dev/null --timeout 10m --no-progress --include-dev-deps
        --skip-dirs '**/.vs' --skip-dirs '**/bin' --skip-dirs '**/obj')
  trivy fs "${args[@]}" --scanners vuln --severity UNKNOWN,LOW,MEDIUM,HIGH,CRITICAL --list-all-pkgs --exit-code 0 --format json --output "$tmp/$kind-vulns.json" "$source" || status=1
  python3 "$script_dir/check-report.py" vuln "$tmp/$kind-vulns.json" --output "$out/$kind-vulnerabilities.json" || status=1
  trivy fs "${args[@]}" --format cyclonedx --output "$tmp/$kind-sbom.cdx.json" "$source" || status=1
  python3 "$script_dir/check-report.py" sbom "$tmp/$kind-sbom.cdx.json" --output "$out/$kind-sbom.cdx.json" || status=1
  trivy fs "${args[@]}" --scanners license --severity UNKNOWN,LOW,MEDIUM,HIGH,CRITICAL --exit-code 0 --format json --output "$tmp/$kind-licenses.json" "$source" || status=1
  python3 "$script_dir/check-report.py" license "$tmp/$kind-licenses.json" --output "$out/$kind-licenses.json" || status=1
done
exit "$status"
