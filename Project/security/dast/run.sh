#!/usr/bin/env bash
set -euo pipefail

# No configurable target and no production secrets. All containers are unexposed,
# and the API's network namespace has no route other than loopback.
here="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
project="$(cd -- "$here/../.." && pwd)"
frontend="$project/Frontend/focusUp"
reports="${DAST_REPORT_DIR:-$(mktemp -d)}"
mkdir -p "$reports"
reports="$(cd -- "$reports" && pwd)"
if [[ -n "$(ls -A "$reports")" ]]; then
    echo "DAST_REPORT_DIR must be empty to prevent stale evidence." >&2
    exit 1
fi
test -s "$frontend/dist/index.html"

# Pinned official registry manifests; update only after review and test.
nginx_image='nginx:alpine@sha256:25a0ee122bb000ec1286aa01f6dd34c8e01fb1a2c730e723398c513093cdc2c8'
zap_image='ghcr.io/zaproxy/zaproxy:2.17.1@sha256:d0fa70b1d435b883ed66ab97f8b50a5406dc75e9fbaeef80a8884293c8f9437c'

scratch="$(mktemp -d)"
name="focusup-dast-$(basename "$scratch" | LC_ALL=C tr '[:upper:]' '[:lower:]' | LC_ALL=C tr -cd 'a-z0-9')"
api="$name-api"
web="$name-web"
scanner="$name-zap"
image="$name:local"
cleanup() {
    # Logs are from disposable, synthetic traffic only.
    docker logs "$api" > "$reports/api.log" 2>&1 || true
    docker logs "$web" > "$reports/web.log" 2>&1 || true
    docker rm -f "$scanner" "$web" "$api" >/dev/null 2>&1 || true
    docker image rm "$image" >/dev/null 2>&1 || true
    rm -rf -- "$scratch"
}
trap cleanup EXIT

python3 "$here/prepare_nginx.py" "$frontend/nginx.conf" "$scratch/default.conf"
# The scanner's unprivileged UID may differ from the runner's. Only a
# throwaway output folder inside the private scratch directory is writable.
scan_output="$scratch/zap-output"
mkdir -- "$scan_output"
chmod 0777 "$scan_output"

# Build the existing E2EHost without copying local, untracked configuration.
# Runtime traffic is isolated; the build step may fetch public NuGet packages.
git -C "$project/.." archive HEAD Project/Backend/Directory.Build.props Project/Backend/FocusUp Project/Backend/FocusUp.E2EHost Project/Database \
    | tar -x -C "$scratch"
docker build --pull --tag "$image" --file "$here/Dockerfile.api" "$scratch/Project"
docker pull "$nginx_image"
docker pull "$zap_image"

docker run --detach --name "$api" --network none \
    --security-opt no-new-privileges:true --cap-drop ALL \
    --tmpfs /test-data:rw,nosuid,nodev,mode=1777 \
    "$image"
[[ "$(docker inspect --format '{{.HostConfig.NetworkMode}}' "$api")" == none ]]

docker run --detach --name "$web" --network "container:$api" \
    --security-opt no-new-privileges:true \
    --mount "type=bind,source=$frontend/dist,target=/usr/share/nginx/html,readonly" \
    --mount "type=bind,source=$scratch/default.conf,target=/etc/nginx/conf.d/default.conf,readonly" \
    "$nginx_image"

# The production Nginx serves built assets. Verify a real API 401 before scanning,
# never silently scan a broken origin.
ready=false
for ((attempt=0; attempt<90; attempt++)); do
    if docker exec "$web" wget -q -O /dev/null http://127.0.0.1/ &&
       docker exec "$web" sh -c 'wget -S -O /dev/null http://127.0.0.1:5167/api/Auth/me 2>&1 | grep -Eq "HTTP/[0-9.]+ 401"' &&
       docker exec "$web" sh -c 'wget -S -O /dev/null http://127.0.0.1/api/Auth/me 2>&1 | grep -Eq "HTTP/[0-9.]+ 401"'; then
        ready=true
        break
    fi
    sleep 2
done
if [[ "$ready" != true ]]; then
    echo "Local DAST test host did not become ready." >&2
    exit 1
fi

# The scanner joins the same network=none namespace. Even mistakenly discovered
# links cannot reach an external host. No active scan job is configured.
set +e
docker run --name "$scanner" --network "container:$api" \
    --security-opt no-new-privileges:true --cap-drop ALL \
    --mount "type=bind,source=$scan_output,target=/zap/wrk" \
    --mount "type=bind,source=$here/zap.yaml,target=/zap/plan.yaml,readonly" \
    "$zap_image" zap.sh -silent -cmd -autorun /zap/plan.yaml 2>&1 \
    | tee "$reports/zap.log"
statuses=("${PIPESTATUS[@]}")
set -e
# Preserve any generated evidence, including when ZAP encounters a plan error.
for file in zap-report.json zap-report.html; do
    if [[ -f "$scan_output/$file" && ! -L "$scan_output/$file" ]]; then
        cp -- "$scan_output/$file" "$reports/$file"
    fi
done
if [[ "${statuses[0]}" -ne 0 || "${statuses[1]}" -ne 0 ]]; then
    echo "ZAP execution/logging failed (exit ${statuses[*]})." >&2
    exit 1
fi
test -s "$reports/zap-report.html"
python3 "$here/check_report.py" "$reports/zap-report.json"
