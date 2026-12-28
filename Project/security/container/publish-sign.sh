#!/usr/bin/env bash
# Manual, owner-authorized release candidates only. Never run on a PR.
set -Eeuo pipefail
test "${GITHUB_EVENT_NAME:-}" = workflow_dispatch
test "${GITHUB_REF:-}" = refs/heads/main
test "${GITHUB_REPOSITORY:-}" = FocusUp-Studio/FocusUp
test "${ENABLE_SIGNED_IMAGES:-}" = true
test "${GITHUB_SHA:-}" = "$(git rev-parse HEAD)"
[[ "$GITHUB_SHA" =~ ^[0-9a-f]{40}$ ]] || exit 2
[[ "$GITHUB_RUN_ID" =~ ^[0-9]+$ && "$GITHUB_RUN_ATTEMPT" =~ ^[0-9]+$ ]] || exit 2
: "${GHCR_TOKEN:?Missing GitHub registry token}"
: "${FOCUSUP_PUBLIC_API_URL:?Configure the approved public API origin before publishing}"

reports="${RUNNER_TEMP:?}/focusup-signing-reports"
tmp=$(mktemp -d)
trap 'docker logout ghcr.io >/dev/null 2>&1 || true; rm -rf -- "$tmp"' EXIT
mkdir -p "$reports"

# Verify private package visibility. An HTTP 404 is permitted only for the
# initial creation (GHCR defaults new package visibility to private); the
# release environment reviewer must also check names/visibility before approval.
package_visibility() {
  local package=$1 permit_missing=$2 code
  code=$(curl -sS --max-time 30 -o "$tmp/package.json" -w '%{http_code}' \
    -H "Authorization: Bearer $GHCR_TOKEN" \
    -H 'Accept: application/vnd.github+json' \
    "https://api.github.com/orgs/FocusUp-Studio/packages/container/$package")
  if [[ "$code" == 404 && "$permit_missing" == true ]]; then
    return
  fi
  if [[ "$code" != 200 ]] || ! jq -e '.visibility == "private"' "$tmp/package.json" >/dev/null; then
    echo "Cannot verify private package visibility: $package ($code). No release approval." >&2
    return 1
  fi
}
packages=(focusup-api-candidate focusup-frontend-candidate)
candidates=(backend-railway frontend)
for package in "${packages[@]}"; do package_visibility "$package" true; done
# Both candidates must be built and scanned successfully in the same job,
# before any registry push. Use only the local image IDs that passed Trivy.
for candidate in "${candidates[@]}"; do
  local_image="focusup-signing-$candidate:$GITHUB_SHA"
  Project/security/container/build-image.sh "$candidate" "$local_image"
  Project/security/container/scan-image.sh "$local_image" "$reports/$candidate"
done

printf '%s' "$GHCR_TOKEN" | docker login ghcr.io -u "$GITHUB_ACTOR" --password-stdin
identity="https://github.com/FocusUp-Studio/FocusUp/.github/workflows/security-signing.yml@refs/heads/main"
issuer=https://token.actions.githubusercontent.com
verify=(--certificate-identity "$identity" --certificate-oidc-issuer "$issuer")
for i in "${!candidates[@]}"; do
  candidate=${candidates[$i]}
  package=${packages[$i]}
  local_image="focusup-signing-$candidate:$GITHUB_SHA"
  image_id=$(cat "$reports/$candidate/image-id.txt")
  [[ $(docker image inspect --format '{{.Id}}' "$local_image") == "$image_id" ]] || exit 1

  repository="ghcr.io/focusup-studio/$package"
  # Unique candidate tag avoids replacing a previous build from the same
  # source commit; use only a content digest as the signed identity.
  tag="$repository:sha-$GITHUB_SHA-run-$GITHUB_RUN_ID-$GITHUB_RUN_ATTEMPT"
  docker tag "$local_image" "$tag"
  docker push "$tag" | tee "$tmp/push.log"
  digest=$(sed -nE 's/.*[[:space:]]digest: (sha256:[0-9a-f]{64}).*/\1/p' "$tmp/push.log" | tail -1)
  [[ "$digest" =~ ^sha256:[0-9a-f]{64}$ ]] || { echo 'No immutable registry digest found' >&2; exit 1; }
  reference="$repository@$digest"

  # A digest is not assumed to equal a local image ID: prove that the remote
  # single-platform manifest refers to the exact scanned local config digest.
  docker buildx imagetools inspect --raw "$reference" > "$tmp/remote-manifest.json"
  if [[ $(jq -er '.config.digest' "$tmp/remote-manifest.json") != "$image_id" ]]; then
    echo 'Published manifest/config does not match the scanned local image' >&2
    exit 1
  fi
  package_visibility "$package" false

  sbom="$reports/$candidate/sbom.cdx.json"
  provenance="$reports/$candidate/provenance.json"
  sbom_sha=$(sha256sum "$sbom" | cut -d' ' -f1)
  image_report_sha=$(sha256sum "$reports/$candidate/vulnerabilities.json" | cut -d' ' -f1)
  # SLSA v1 predicate format, self-reported by the build job (not a SLSA
  # level claim). Base image full material pinning remains future work.
  jq -n --arg candidate "$candidate" --arg source "git+https://github.com/$GITHUB_REPOSITORY" \
    --arg branch "$GITHUB_REF" --arg commit "$GITHUB_SHA" --arg identity "$identity" \
    --arg run "https://github.com/$GITHUB_REPOSITORY/actions/runs/$GITHUB_RUN_ID/attempts/$GITHUB_RUN_ATTEMPT" \
    --arg imageID "$image_id" --arg api "$FOCUSUP_PUBLIC_API_URL" \
    --arg sbom "$sbom_sha" --arg scan "$image_report_sha" \
    '{
      buildDefinition: {
        buildType: "https://github.com/FocusUp-Studio/FocusUp/tree/main/Project/security/container",
        externalParameters: {source: $source, ref: $branch, candidate: $candidate, publicApiOrigin: (if $candidate == "frontend" then $api else "" end)},
        internalParameters: {localImageConfigDigest: $imageID},
        resolvedDependencies: [{uri: $source, digest: {gitCommit: $commit}}]
      },
      runDetails: {
        builder: {id: $identity},
        metadata: {invocationId: $run},
        byproducts: [
          {name: "sbom.cdx.json", digest: {sha256: $sbom}},
          {name: "vulnerabilities.json", digest: {sha256: $scan}}
        ]
      }
    }' > "$provenance"

  cosign sign --yes "$reference"
  cosign attest --yes --type cyclonedx --predicate "$sbom" "$reference"
  cosign attest --yes --type slsaprovenance1 --predicate "$provenance" "$reference"
  cosign verify "${verify[@]}" "$reference" > "$reports/$candidate/signature-verification.json"
  cosign verify-attestation "${verify[@]}" --type cyclonedx "$reference" > "$reports/$candidate/sbom-verification.json"
  cosign verify-attestation "${verify[@]}" --type slsaprovenance1 "$reference" > "$reports/$candidate/provenance-verification.json"
  printf '%s\n' "$reference" > "$reports/$candidate/signed-image-reference.txt"
  printf 'Verified signed candidate: %s\n' "$reference" >> "$GITHUB_STEP_SUMMARY"
done
