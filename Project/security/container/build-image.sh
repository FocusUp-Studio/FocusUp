#!/usr/bin/env bash
# Build a named local runtime candidate. No registry or deployment access.
set -Eeuo pipefail
if [[ $# -ne 2 ]]; then
  echo 'Usage: build-image.sh <backend-railway|backend-compose|frontend> <local-image>' >&2
  exit 2
fi
candidate=$1
image=$2
repo_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)
cd "$repo_root"

revision=$(git rev-parse HEAD)
if [[ -n "${GITHUB_SHA:-}" && "$GITHUB_SHA" != "$revision" ]]; then
  echo 'Checked-out commit does not match GITHUB_SHA' >&2
  exit 2
fi
if [[ ! "$revision" =~ ^[0-9a-f]{40}$ ]]; then
  echo 'Malformed source revision' >&2
  exit 2
fi

# Build only committed tracked content from the exact identified revision. A
# developer's untracked credentials, database, uploads or IDE files cannot
# enter a production build context even if excluded patterns are incomplete.
context=$(mktemp -d)
trap 'rm -rf -- "$context"' EXIT
git archive "$revision" Project | tar -x -C "$context"
cd "$context"
version_output=$(python3 Project/security/version/check_version.py)
version=${version_output#FocusUp version: }
if [[ "$version" == "$version_output" ]]; then
  echo 'Cannot determine the verified project version' >&2
  exit 2
fi


args=(--pull --label "org.opencontainers.image.source=https://github.com/FocusUp-Studio/FocusUp"
      --label "org.opencontainers.image.revision=$revision"
      --label "org.opencontainers.image.version=$version"
      --build-arg "FOCUSUP_SOURCE_REVISION=$revision"
      --build-arg "FOCUSUP_RELEASE_VERSION=$version" --tag "$image")
case "$candidate" in
  backend-railway)
    docker build "${args[@]}" --target production --file Project/Backend/FocusUp/Dockerfile.railway Project
    ;;
  backend-compose)
    docker build "${args[@]}" --target production --file Project/Backend/FocusUp/Dockerfile Project/Backend/FocusUp
    ;;
  frontend)
    # No API access during build. Default is the documented public Railway endpoint.
    api=${FOCUSUP_PUBLIC_API_URL:-https://focusup-api.up.railway.app}
    # Exact origin is also enforced by the production nginx Content-Security-Policy.
    # A future domain change needs a reviewed change to both files.
    api=${api%/}
    if [[ "$api" != https://focusup-api.up.railway.app ]]; then
      echo 'FOCUSUP_PUBLIC_API_URL must match the reviewed Railway API origin' >&2
      exit 2
    fi
    docker build "${args[@]}" --target production --build-arg "VITE_API_URL=${api%/}" --file Project/Frontend/focusUp/Dockerfile Project/Frontend/focusUp
    ;;
  *) echo "Unknown image candidate: $candidate" >&2; exit 2 ;;
esac
