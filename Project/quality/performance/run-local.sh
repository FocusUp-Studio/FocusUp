#!/usr/bin/env bash
set -euo pipefail

# Test-only host with SQLite and a file mailbox, not Resend.
# Refuse an occupied port instead of borrowing a service.
script_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
project_dir="$(cd -- "$script_dir/../.." && pwd)"
k6_bin="${K6_BIN:-k6}"
command -v "$k6_bin" >/dev/null || { echo 'k6 is required.' >&2; exit 1; }
command -v dotnet >/dev/null || { echo '.NET SDK 10 is required.' >&2; exit 1; }

if ! python3 - <<'PY'
import socket
for address, family in [('127.0.0.1', socket.AF_INET), ('::1', socket.AF_INET6)]:
    with socket.socket(family, socket.SOCK_STREAM) as sock:
        sock.settimeout(0.5)
        if sock.connect_ex((address, 5167)) == 0:
            raise SystemExit('Port 5167 already occupied. Refusing existing target.')
PY
then exit 1; fi

workspace="$(mktemp -d)"
pid=""
cleanup() {
  if [ -n "$pid" ]; then
    kill "$pid" 2>/dev/null || true
    for i in {1..20}; do
      kill -0 "$pid" 2>/dev/null || break
      sleep 0.25
    done
    kill -KILL "$pid" 2>/dev/null || true
    wait "$pid" 2>/dev/null || true
  fi
  rm -rf -- "$workspace"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

dotnet build "$project_dir/Backend/FocusUp.E2EHost/FocusUp.E2EHost.csproj" -c Release --nologo > "$workspace/build.log" 2>&1 || {
  cat "$workspace/build.log" >&2
  exit 1
}

# Use the built executable directly to clean up the exact child on exit.
env FOCUSUP_E2E_DIR="$workspace/data" PORT=5167 ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing \
  Logging__LogLevel__Default=Warning \
  dotnet "$project_dir/Backend/FocusUp.E2EHost/bin/Release/net10.0/FocusUp.E2EHost.dll" \
  > "$workspace/host.log" 2>&1 &
pid=$!

# Readiness must come from this process, not an existing local service.
ready=0
for i in {1..120}; do
  kill -0 "$pid" 2>/dev/null || { cat "$workspace/host.log" >&2; exit 1; }
  if grep -q 'FocusUp E2E backend ready at http://localhost:5167' "$workspace/host.log" &&
    curl --noproxy '*' --silent --fail --max-time 2 http://127.0.0.1:5167/swagger/v1/swagger.json >/dev/null; then
    ready=1
    break
  fi
  sleep 1
done
[ "$ready" = 1 ] || { cat "$workspace/host.log" >&2; exit 1; }

# Use an empty config and explicitly disable external reporting/output.
printf '{}\n' > "$workspace/k6-config.json"
env -u K6_OUT -u K6_CLOUD_TOKEN -u K6_TRACES_OUTPUT -u HTTP_PROXY -u HTTPS_PROXY -u ALL_PROXY \
  -u http_proxy -u https_proxy -u all_proxy K6_NO_USAGE_REPORT=true FOCUSUP_K6_ISOLATED=1 \
  "$k6_bin" run --config "$workspace/k6-config.json" "$script_dir/api-load.js"
