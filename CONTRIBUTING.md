# Contributing to FocusUp

## Branch and review workflow

Create a focused feature or fix branch from `develop`. Use English Conventional Commit
messages (e.g. `fix(auth): validate refresh session`), with one concern per commit.
Open a pull request to `develop`; `main` is the production release branch.

Both protected branches require a pull request, one independent approval, resolved
review conversations, passing required checks, and fresh approval after new reviewable
pushes. Neither authors nor automation should bypass these requirements. Force pushes
and branch deletion are blocked on protected branches. Prefer a squash merge with a
clear English Conventional Commit title. `main` also requires linear history and
code-owner review for paths identified by CODEOWNERS.

## Local verification

Run the repository's relevant Makefile targets and the CI checks described in
[`Documentation/security-quality-guidelines.md`](Documentation/security-quality-guidelines.md).
Use an isolated database and test accounts, local API targets, and never a production
secret. Do not publish images or deploy from a feature pull request. See
[`Documentation/Security/README.md`](Documentation/Security/README.md) and
[`SECURITY.md`](SECURITY.md) for security and vulnerability reporting.

If a test, scanner or quality gate fails, fix the cause with regression coverage.
Do not suppress findings or change thresholds merely to obtain a passing check.
Any approved, time-limited deviation must meet the documented risk policy.
