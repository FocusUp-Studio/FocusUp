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
