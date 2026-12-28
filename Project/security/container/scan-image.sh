#!/usr/bin/env bash
# Scan only the supplied local image. Reports contain no raw secret matches.
set -Eeuo pipefail
if [[ $# -ne 2 ]]; then
  echo 'Usage: scan-image.sh <local-image> <report-dir>' >&2; exit 2
fi
image=$1
out=$2
script_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
mkdir -p "$out"
tmp=$(mktemp -d)
trap 'rm -rf -- "$tmp"' EXIT
image_id=$(docker image inspect --format '{{.Id}}' "$image")
[[ "$image_id" =~ ^sha256:[0-9a-f]{64}$ ]] || { echo 'No valid local image ID' >&2; exit 2; }
printf '%s\n' "$image_id" > "$out/image-id.txt"
status=0
printf "{}\n" > "$tmp/trivy.yaml"
printf "{}\n" > "$tmp/trivy-secret.yaml"
all=(--config "$tmp/trivy.yaml" --image-src docker --ignorefile /dev/null --timeout 10m --no-progress)
severity=UNKNOWN,LOW,MEDIUM,HIGH,CRITICAL

# Produce all-severity evidence; never use --ignore-unfixed. The Python gate
# reads full results, including vulnerabilities without fixes.
if trivy image "${all[@]}" --scanners vuln --severity "$severity" --list-all-pkgs --exit-code 0 --exit-on-eol 1 --format json --output "$tmp/vulns.json" "$image"; then
  :
else
  echo 'Vulnerability scan failed or an end-of-life OS was detected' >&2
  status=1
fi
python3 "$script_dir/check-report.py" vuln "$tmp/vulns.json" --image-id "$image_id" --output "$out/vulnerabilities.json" || status=1

trivy image "${all[@]}" --scanners license --severity "$severity" --exit-code 0 --format json --output "$tmp/licenses.json" "$image" || status=1
python3 "$script_dir/check-report.py" license "$tmp/licenses.json" --image-id "$image_id" --output "$out/licenses.json" || status=1

trivy image "${all[@]}" --format cyclonedx --output "$tmp/sbom.cdx.json" "$image" || status=1
python3 "$script_dir/check-report.py" sbom "$tmp/sbom.cdx.json" --output "$out/sbom.cdx.json" || status=1

# Raw Trivy secret reports may include matching text. Keep them in the private
# temporary directory; retain only the finding count in logs.
trivy image "${all[@]}" --scanners secret --image-config-scanners secret --secret-config "$tmp/trivy-secret.yaml" --severity "$severity" --exit-code 1 --format json --output "$tmp/secrets.json" "$image" || status=1
python3 "$script_dir/check-report.py" secret "$tmp/secrets.json" --image-id "$image_id" || status=1

# Fail if a local tag was replaced while scanning.
[[ $(docker image inspect --format '{{.Id}}' "$image") == "$image_id" ]] || { echo 'Image changed during scanning' >&2; status=1; }

exit "$status"
