"""Select a release path before accessing registry or deployment credentials."""

import argparse
import os
import sys
from collections.abc import Mapping

REPOSITORY = "FocusUp-Studio/FocusUp"
MAIN = "refs/heads/main"
WORKFLOW_REF = f"{REPOSITORY}/.github/workflows/main.yml@{MAIN}"
ROLLBACK_FIELDS = ("PRIOR_SHA", "PRIOR_VERSION", "PRIOR_BACKEND", "PRIOR_FRONTEND")


class PolicyError(ValueError):
    """An explicit release request cannot safely be fulfilled."""


def _enabled(env: Mapping[str, str], key: str) -> bool:
    value = env.get(key, "")
    if value not in ("", "false", "true"):
        raise PolicyError(f"Invalid boolean for {key}.")
    return value == "true"


def select_mode(env: Mapping[str, str]) -> str:
    """Return disabled, candidate, deploy or rollback; reject ambiguous input."""
    event = env.get("GITHUB_EVENT_NAME")
    if (
        env.get("GITHUB_REPOSITORY") != REPOSITORY
        or env.get("GITHUB_REF") != MAIN
        or env.get("GITHUB_WORKFLOW_REF") != WORKFLOW_REF
        or event not in ("push", "workflow_dispatch")
    ):
        raise PolicyError("Only the protected main workflow may select a release.")

    bootstrap = _enabled(env, "BOOTSTRAP")
    acknowledged = _enabled(env, "ACK")
    rollback_fields = [bool(env.get(key)) for key in ROLLBACK_FIELDS]
    rollback_requested = any(rollback_fields) or acknowledged

    if event == "push":
        if bootstrap or rollback_requested:
            raise PolicyError("Push events cannot request candidate publication or rollback.")
        return "deploy" if _enabled(env, "FOCUSUP_ENABLE_IMMUTABLE_DEPLOY") else "disabled"

    if bootstrap:
        if rollback_requested:
            raise PolicyError("Candidate publication cannot include rollback inputs.")
        if not _enabled(env, "FOCUSUP_ENABLE_CANDIDATE_PUBLISH"):
            raise PolicyError("Candidate publication is disabled; configure the protected candidate environment first.")
        return "candidate"

    if rollback_requested and (not all(rollback_fields) or not acknowledged):
        raise PolicyError("Rollback requires all prior release fields and schema acknowledgement.")
    if not _enabled(env, "FOCUSUP_ENABLE_IMMUTABLE_DEPLOY"):
        raise PolicyError("Immutable production deployment is disabled; complete staging first.")
    return "rollback" if rollback_requested else "deploy"


def main(args: list[str], env: Mapping[str, str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--expect", choices=("candidate", "deploy"))
    options = parser.parse_args(args)
    try:
        mode = select_mode(env)
        if options.expect is not None and mode != options.expect:
            raise PolicyError("Publication mode does not match the authorized workflow path.")
        print(mode)
    except PolicyError as error:
        print(str(error), file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:], os.environ))
