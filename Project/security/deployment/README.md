# Deployment readiness and smoke checks
Both production images embed a source commit and SemVer at build time using
`../container/build-image.sh`. Their anonymous `/health` endpoint returns only
`status`, `revision` and `version`. The backend also checks SQLite read-only
and verifies all known migrations; missing storage or schema returns 503. Neither
endpoint exposes configuration, database contents or credentials. Explicit
`Cache-Control: no-store` prevents stale release identity.

Run local script fixtures with
`python3 -m unittest discover -s Project/security/deployment -p 'test_*.py'`.
The backend test suite checks readiness and fail-closed SQLite behavior.
After an explicitly authorized production deployment, run
`python3 Project/security/deployment/smoke.py --production --revision <40-char-sha> --version <semver>`.
It checks the exact baked identity of both services, health, asset loading,
security headers, anonymous API access and public-origin CORS. It uses no
credentials and does not mutate or create data. The script is not an uptime
monitor and does not establish full end-to-end production correctness.

## Operator migration and immutable releases

Until the repository variable `FOCUSUP_ENABLE_IMMUTABLE_DEPLOY=true` is
explicitly set, a protected main push runs CI but fails at release authorization.
The previous tag-based `railway redeploy` behavior is intentionally removed.
Pull requests run CI only and require no production secrets. Never enable the
new pipeline without a verified staging rehearsal.

Required configuration:
- GitHub repository variable `FOCUSUP_ENABLE_IMMUTABLE_DEPLOY`: initially
  unset/false. Protected GitHub environment **production** restricted to main,
  with independent reviewer / prevent self-review, and no protection bypass.
- Environment variable `FOCUSUP_DOCKERHUB_NAMESPACE`: owner-approved Docker Hub
  namespace with existing public `focusup-api` and `focusup-frontend`
  repositories. Railway private registry credentials require an eligible paid
  plan; this workflow never creates repositories or changes visibility.
- Environment secrets `DOCKERHUB_USERNAME`, `DOCKERHUB_TOKEN`: least-privilege
  credential scoped to write these repositories, no delete.
- Environment variables `FOCUSUP_RAILWAY_PROJECT_ID`,
  `FOCUSUP_RAILWAY_ENVIRONMENT_ID`, `FOCUSUP_RAILWAY_BACKEND_ID`,
  `FOCUSUP_RAILWAY_FRONTEND_ID`: exact existing IDs, environment name
  `production`, services `focusup-api` and `focusup-frontend`.
- Environment secret `RAILWAY_TOKEN`: environment-scoped Railway project
  access token. Do not use a personal/team admin token.
- Disable Railway automatic image updates and Git source deployment; configure
  both public domains with **explicit target port 8080**, set Railway PORT=8080
  on both services and readiness path `/health`; clear build/start overrides.
  The frontend now runs as UID/GID 101 on port 8080, not port 80. Keep backend
  at one replica with a persistent SQLite volume writable by its non-root
  application UID. Verify TLS termination, backup/restore and schema
  compatibility. Development Compose keeps port 5173 on loopback; for local
  production target explicitly set `FRONTEND_CONTAINER_PORT=8080` and use the
  reviewed production API origin (CSP intentionally does not allow arbitrary
  local production API origins).
- Initial migration needs a signed known-good immutable release before automatic
  update: manually dispatch main with `bootstrap_publish_only=true` after
  configuring the protected release environment. This builds/scans/signs both
  images but does not touch Railway. Use the resulting exact digest references
  in a separate staging environment, verify actual Railway deployed digest
  metadata, port/volume/schema/health/smoke, then perform a separately authorized
  operator cutover. If Railway does not expose `deployment.meta.imageDigest`
  matching the requested manifest digest, the deployment gate intentionally
  fails closed. The field is not guaranteed by the public GraphQL scalar schema:
  establish it in staging before enabling any automated production update.
  Never remove this verification to work around a provider mismatch.

Main release workflow scans exact locally built images before publication,
compares each pushed manifest config digest to the scanned local image ID,
signs and attests exact remote digests with GitHub OIDC/Cosign, verifies the
signatures and records both release and previous references. The source update
uses Railway `environmentPatchCommit` with an explicit environment ID and only
the selected service source image; `serviceInstanceUpdate` and
`serviceConnect` are not used because their scope may extend to other
environments. The release checks successful new deployment IDs, actual image
digest readback and both HTTP baked identities. The Railway public API schema
was inspected at CLI v5.91.2. Live API behavior and Docker execution still
require staging validation; local automated fixtures do not replace it.

For a healthy current release with an earlier signed version, dispatch main
with the earlier `rollback_revision`, `rollback_version`,
`rollback_backend`, `rollback_frontend` from its release manifest and confirm
`acknowledge_schema_compatible` only after verifying a current backup and
schema compatibility. No automatic rollback is attempted after a failed or
partially applied release. If health or digest preflight fails, stop, inspect
the previous-release manifest and actual provider state, recover via an
explicitly authorized operator procedure; rolling back an image cannot undo
SQLite migrations. Retain prior signed images/manifest and verified backups
independently of the 30-day workflow evidence retention.

References: [Railway API](https://docs.railway.com/integrations/api),
[Railway CLI v5.91.2 API schema and patch source](https://github.com/railwayapp/cli/tree/v5.91.2/src/gql),
[healthchecks](https://docs.railway.com/deployments/healthchecks),
[private registries](https://docs.railway.com/builds/private-registries),
[Cosign](https://docs.sigstore.dev/cosign/signing/signing_with_containers/).
