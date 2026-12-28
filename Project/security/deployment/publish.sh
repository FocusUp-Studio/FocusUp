#!/usr/bin/env bash
# Protected main only; build and scan before any push.
set -Eeuo pipefail
[[ "${GITHUB_REPOSITORY:-}" == FocusUp-Studio/FocusUp && "${GITHUB_REF:-}" == refs/heads/main &&
   ( "${GITHUB_EVENT_NAME:-}" == push || "${GITHUB_EVENT_NAME:-}" == workflow_dispatch ) &&
   "${GITHUB_SHA:-}" == "$(git rev-parse HEAD)" ]]
[[ $# == 1 && ( "$1" == candidate || "$1" == deploy ) ]]
# Re-evaluate the selection before reading any credentials or contacting Docker Hub.
python3 Project/security/deployment/release_policy.py --expect "$1" >/dev/null
[[ "$GITHUB_SHA" =~ ^[a-f0-9]{40}$ && "$GITHUB_RUN_ID" =~ ^[0-9]+$ && "$GITHUB_RUN_ATTEMPT" =~ ^[0-9]+$ ]]
[[ "${FOCUSUP_DOCKERHUB_NAMESPACE:-}" =~ ^[a-z0-9][a-z0-9_-]{1,29}$ ]]
: "${DOCKERHUB_USERNAME:?}" "${DOCKERHUB_TOKEN:?}"
export DOCKER_CONFIG
DOCKER_CONFIG=$(mktemp -d)
trap 'rm -rf -- "$DOCKER_CONFIG"' EXIT
reports="${RUNNER_TEMP:?}/focusup-release"
mkdir -p "$reports"
revision=$GITHUB_SHA
version=$(python3 Project/security/version/check_version.py)
version=${version#FocusUp version: }
[[ "$version" =~ ^[A-Za-z0-9.+-]{1,80}$ ]]
candidates=(backend-railway frontend)
packages=(focusup-api focusup-frontend)
# Never create or expose a repository. Railway free deployment requires
# existing public repositories, explicitly selected by the owner.
for package in "${packages[@]}"; do
  curl --silent --show-error --fail --max-time 20 \
    "https://hub.docker.com/v2/namespaces/$FOCUSUP_DOCKERHUB_NAMESPACE/repositories/$package" |
    jq -e --arg package "$package" '.is_private == false and .name == $package' >/dev/null
done
for candidate in "${candidates[@]}"; do
  local_image="focusup-release-$candidate:$revision"
  Project/security/container/build-image.sh "$candidate" "$local_image"
  Project/security/container/scan-image.sh "$local_image" "$reports/$candidate"
done
# Exercise the exact scanned non-root frontend before any push.
Project/security/deployment/test-frontend-runtime.sh "focusup-release-frontend:$revision" "$revision" "$version"
printf '%s' "$DOCKERHUB_TOKEN" | docker login docker.io -u "$DOCKERHUB_USERNAME" --password-stdin
identity="https://github.com/FocusUp-Studio/FocusUp/.github/workflows/main.yml@refs/heads/main"
verify=(--certificate-identity "$identity" --certificate-oidc-issuer https://token.actions.githubusercontent.com)
for i in "${!candidates[@]}"; do
  candidate=${candidates[$i]}
  package=${packages[$i]}
  local_image="focusup-release-$candidate:$revision"
  image_id=$(cat "$reports/$candidate/image-id.txt")
  [[ $(docker image inspect --format '{{.Id}}' "$local_image") == "$image_id" ]]
  repository="docker.io/$FOCUSUP_DOCKERHUB_NAMESPACE/$package"
  tag="$repository:sha-$revision-run-$GITHUB_RUN_ID-$GITHUB_RUN_ATTEMPT"
  docker tag "$image_id" "$tag"
  docker push "$tag" | tee "$reports/$candidate/push.log"
  digest=$(sed -nE 's/.*[[:space:]]digest: (sha256:[0-9a-f]{64}).*/\1/p' "$reports/$candidate/push.log" | tail -1)
  [[ "$digest" =~ ^sha256:[0-9a-f]{64}$ ]]
  reference="$repository@$digest"
  [[ "$(docker buildx imagetools inspect --raw "$reference" | jq -er '.config.digest')" == "$image_id" ]]
  sbom="$reports/$candidate/sbom.cdx.json"
  provenance="$reports/$candidate/provenance.json"
  jq -n --arg sha "$revision" --arg version "$version" --arg config "$image_id" \
    --arg sbom "$(sha256sum "$sbom" | cut -d' ' -f1)" \
    --arg report "$(sha256sum "$reports/$candidate/vulnerabilities.json" | cut -d' ' -f1)" \
    '{revision:$sha, version:$version, localConfigDigest:$config, sbomSha256:$sbom, vulnerabilityReportSha256:$report}' > "$provenance"
  cosign sign --yes "$reference"
  cosign attest --yes --type cyclonedx --predicate "$sbom" "$reference"
  cosign attest --yes --type custom --predicate "$provenance" "$reference"
  cosign verify "${verify[@]}" "$reference" > "$reports/$candidate/signature.json"
  cosign verify-attestation "${verify[@]}" --type cyclonedx "$reference" > "$reports/$candidate/sbom-verification.json"
  cosign verify-attestation "${verify[@]}" --type custom "$reference" > "$reports/$candidate/provenance-verification.json"
  printf '%s\n' "$reference" > "$reports/$candidate/reference.txt"
done
jq -n --arg sha "$revision" --arg version "$version" \
  --arg backend "$(cat "$reports/backend-railway/reference.txt")" \
  --arg frontend "$(cat "$reports/frontend/reference.txt")" \
  '{schema:1, revision:$sha, version:$version, backend:$backend, frontend:$frontend}' > "$reports/release.json"
