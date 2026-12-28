#!/usr/bin/env bash
# Local-only Sonar Community analysis. No infrastructure provisioning or release/deploy.
set -euo pipefail
umask 077
ROOT=$(git -C "$(dirname "$0")" rev-parse --show-toplevel)
cd "$ROOT"
: "${SONAR_TOKEN:?Set a project-scoped analysis token in the current shell.}"
: "${SONAR_PROJECT_KEY:?Set the local private project key.}"
SONAR_HOST_URL=${SONAR_HOST_URL:-http://127.0.0.1:9000}
export SONAR_HOST_URL SONAR_TOKEN
python3 - <<'PY'
import os
from urllib.parse import urlsplit
u=urlsplit(os.environ['SONAR_HOST_URL'])
if u.scheme not in ('http','https') or u.hostname not in ('localhost','127.0.0.1','::1') or u.username or u.password or u.path not in ('','/') or u.query or u.fragment:
    raise SystemExit('Local Sonar only: use the loopback server address without credentials or paths.')
PY
export NO_PROXY="localhost,127.0.0.1,::1,${NO_PROXY:-}"
export no_proxy="$NO_PROXY"
command -v dotnet-sonarscanner >/dev/null || { echo 'Install the official SonarScanner for .NET first.' >&2; exit 1; }
# Keep scanner and coverage artifacts private without overriding the application's
# standard OS temporary directory (the same environment as the normal test job).
ARTIFACTS=$(mktemp -d "${SONAR_PRIVATE_WORK_DIR:-${TMPDIR:-/tmp}}/focusup-sonar-XXXXXX")
echo "Coverage artifacts: $ARTIFACTS"
# Only the fixed stage label is written; logs and task metadata stay runner-private.
mark_stage() {
  if [[ -n ${SONAR_STAGE_FILE:-} ]]; then printf '%s\n' "$1" > "$SONAR_STAGE_FILE"; fi
}
# Install exactly the checked-in frontend lockfile; do not modify project dependency versions.
(
  cd Project/Frontend/focusUp
  mark_stage frontend-install
  npm ci --no-audit --no-fund
  # Requires the matching pinned @vitest/coverage-v8 in the checked-in lockfile.
  mark_stage frontend-coverage
  npm exec --offline -- vitest run --maxWorkers=2 --coverage --coverage.reporter=lcov --coverage.reporter=text-summary --coverage.reportsDirectory="$ARTIFACTS/frontend"
)
mark_stage lcov-normalization
python3 - "$ARTIFACTS" "$ROOT" <<'PY'
import pathlib,sys
art=pathlib.Path(sys.argv[1]); frontend=pathlib.Path(sys.argv[2])/'Project/Frontend/focusUp'
raw=art/'frontend/lcov.info'; output=art/'lcov.info'
with raw.open() as old, output.open('w') as new:
    for line in old:
        if line.startswith('SF:'):
            path=pathlib.Path(line[3:].strip())
            if not path.is_absolute(): path=frontend/path
            path=path.resolve()
            if not path.is_relative_to(frontend.resolve()) or not path.is_file(): raise SystemExit('Unexpected LCOV source file: '+str(path))
            line=f'SF:{path}\n'
        new.write(line)
PY
# Run only the repository's isolated utility tests; no analysis/deployment token
# is needed by Python or Node CLI coverage collection.
mark_stage utility-coverage
env -u SONAR_TOKEN -u SONAR_ADMIN_TOKEN -u RAILWAY_TOKEN \
  bash Project/security/sonar/collect-utility-coverage.sh "$ARTIFACTS/utilities"
# The validated exact test paths affect coverage only, never issue analysis.
utility_test_exclusions=$(<"$ARTIFACTS/utilities/test-coverage-exclusions.txt")
[[ -n "$utility_test_exclusions" ]] || { echo 'Missing utility test coverage scope.' >&2; exit 2; }
# The source root includes .NET and Vue/TypeScript; do NOT use the JS scanner alone.
REVISION=$(git rev-parse HEAD)
VERSION=$(node -p "require('./Project/Frontend/focusUp/package.json').version")
cache_args=()
if [[ -n ${SONAR_USER_HOME:-} ]]; then
  mkdir -p "$SONAR_USER_HOME"
  cache_args=(/d:sonar.userHome="$SONAR_USER_HOME")
fi
# Official metadata property makes task location explicit even if scanner defaults change.
metadata_args=()
if [[ -n ${SONAR_TASK_METADATA:-} ]]; then
  metadata_args=(/d:sonar.scanner.metadataFilePath="$SONAR_TASK_METADATA")
fi
jre_args=()
if [[ ${SONAR_USE_HOST_JDK:-} == 1 ]]; then
  java -version >/dev/null 2>&1
  jre_args=(/d:sonar.scanner.skipJreProvisioning=true)
fi
mark_stage scanner-begin
dotnet-sonarscanner begin "${cache_args[@]}" "${metadata_args[@]}" "${jre_args[@]}" \
  /k:"$SONAR_PROJECT_KEY" /v:"$VERSION" \
  /d:sonar.host.url="$SONAR_HOST_URL" /d:sonar.token="$SONAR_TOKEN" \
  /d:sonar.projectBaseDir="$ROOT" /d:sonar.scm.revision="$REVISION" /d:sonar.scanner.scanAll=true \
  /d:sonar.cs.opencover.reportsPaths="$ARTIFACTS/backend/*/coverage.opencover.xml" \
  /d:sonar.javascript.lcov.reportPaths="$ARTIFACTS/lcov.info,$ARTIFACTS/utilities/node.lcov" \
  /d:sonar.python.coverage.reportPaths="$ARTIFACTS/utilities/python.xml" \
  /d:sonar.nodejs.executable="$(command -v node)" \
  /d:sonar.exclusions='**/node_modules/**,**/dist/**,Project/Frontend/focusUp/coverage/**,Project/coverage/**,**/bin/**,**/obj/**,**/test-results/**,**/playwright-report/**' \
  /d:sonar.coverage.exclusions="**/__tests__/**,**/e2e/**,**/FocusUp.Tests/**,**/FocusUp.E2EHost/**,**/*.spec.ts,**/*.test.ts,$utility_test_exclusions" \
  /d:sonar.qualitygate.ignoreSmallChanges=false /d:sonar.qualitygate.wait=true
# Run real backend tests with an OpenCover report; failure prevents scanner completion.
settings=()
if [[ -f Project/Backend/FocusUp.Tests/coverage.runsettings ]]; then
  settings=(--settings Project/Backend/FocusUp.Tests/coverage.runsettings)
fi
mark_stage backend-coverage
dotnet test Project/Backend/FocusUp.Tests/FocusUp.Tests.csproj --configuration Release "${settings[@]}" \
  --collect:'XPlat Code Coverage' --results-directory "$ARTIFACTS/backend" \
  --logger 'trx;LogFileName=sonar-backend-tests.trx' \
  -- DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Format=opencover
mark_stage opencover-validation
find "$ARTIFACTS/backend" -mindepth 2 -maxdepth 2 -name coverage.opencover.xml -print -quit | grep -q .
mark_stage scanner-end
dotnet-sonarscanner end /d:sonar.token="$SONAR_TOKEN"
mark_stage completed
