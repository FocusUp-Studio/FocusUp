#!/usr/bin/env bash
# Test exact immutable local image with no network/capabilities and read-only root filesystem.
set -Eeuo pipefail
[[ $# == 3 ]]
image=$1 revision=$2 version=$3
[[ "$revision" =~ ^[a-f0-9]{40}$ && "$version" =~ ^[A-Za-z0-9.+-]{1,80}$ ]]
container=$(docker run -d --network none --cap-drop ALL --security-opt no-new-privileges:true \
  --read-only --tmpfs /tmp/nginx:rw,nosuid,nodev,uid=101,gid=101,mode=0700 "$image")
trap 'docker rm -f "$container" >/dev/null 2>&1 || true' EXIT
[[ "$(docker exec "$container" id -u)" == 101 ]]
for _ in {1..30}; do
  if docker exec "$container" wget -qO- http://127.0.0.1:8080/health |
      jq -e --arg sha "$revision" --arg v "$version" '. == {status:"ok",revision:$sha,version:$v}' >/dev/null &&
     docker exec "$container" wget -qO- http://127.0.0.1:8080/ | grep -q '<html'; then
    exit 0
  fi
  sleep 1
done
echo 'Non-root frontend readiness failed' >&2
exit 1
