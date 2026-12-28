"""Offline release path tests; never publish an image or contact Railway."""

import contextlib
import io
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

from release_policy import MAIN, REPOSITORY, WORKFLOW_REF, PolicyError, main, select_mode
from railway import GateError, config

ROOT = Path(__file__).resolve().parents[3]
PRIOR = {
    "PRIOR_SHA": "a" * 40,
    "PRIOR_VERSION": "1.2.3",
    "PRIOR_BACKEND": "docker.io/example/focusup-api@sha256:" + "b" * 64,
    "PRIOR_FRONTEND": "docker.io/example/focusup-frontend@sha256:" + "c" * 64,
    "ACK": "true",
}


def context(event="push", **changes):
    return {
        "GITHUB_REPOSITORY": REPOSITORY,
        "GITHUB_REF": MAIN,
        "GITHUB_WORKFLOW_REF": WORKFLOW_REF,
        "GITHUB_EVENT_NAME": event,
        **changes,
    }


class ReleasePolicyTests(unittest.TestCase):
    def test_disabled_main_push_is_successful_and_does_not_publish(self):
        for flag in ("", "false"):
            for candidate in ("", "false", "true"):
                with self.subTest(flag=flag, candidate=candidate):
                    env = context(
                        FOCUSUP_ENABLE_IMMUTABLE_DEPLOY=flag,
                        FOCUSUP_ENABLE_CANDIDATE_PUBLISH=candidate,
                    )
                    self.assertEqual(select_mode(env), "disabled")

    def test_enabled_main_push_deploys_only(self):
        self.assertEqual(select_mode(context(FOCUSUP_ENABLE_IMMUTABLE_DEPLOY="true")), "deploy")

    def test_staging_manual_dispatch_requires_distinct_opt_in(self):
        for flag in ("", "false", "true"):
            env = context(
                "workflow_dispatch",
                BOOTSTRAP="true",
                FOCUSUP_ENABLE_IMMUTABLE_DEPLOY=flag,
                FOCUSUP_ENABLE_CANDIDATE_PUBLISH="true",
            )
            self.assertEqual(select_mode(env), "candidate")

        for flag in ("", "false"):
            with self.assertRaises(PolicyError):
                select_mode(context(
                    "workflow_dispatch", BOOTSTRAP="true",
                    FOCUSUP_ENABLE_CANDIDATE_PUBLISH=flag,
                    FOCUSUP_ENABLE_IMMUTABLE_DEPLOY="true",
                ))

    def test_production_manual_dispatch_never_uses_candidate_flag(self):
        with self.assertRaises(PolicyError):
            select_mode(context("workflow_dispatch", FOCUSUP_ENABLE_CANDIDATE_PUBLISH="true"))
        self.assertEqual(
            select_mode(context("workflow_dispatch", FOCUSUP_ENABLE_IMMUTABLE_DEPLOY="true")),
            "deploy",
        )

    def test_railway_config_refuses_candidate_and_wrong_operation_before_credentials(self):
        settings = {
            "FOCUSUP_RAILWAY_PROJECT_ID": "1" * 36,
            "FOCUSUP_RAILWAY_ENVIRONMENT_ID": "2" * 36,
            "FOCUSUP_RAILWAY_BACKEND_ID": "3" * 36,
            "FOCUSUP_RAILWAY_FRONTEND_ID": "4" * 36,
            "FOCUSUP_DOCKERHUB_NAMESPACE": "example",
            "RAILWAY_TOKEN": "synthetic-fixture",
            "FOCUSUP_ENABLE_IMMUTABLE_DEPLOY": "true",
        }
        candidate = context("workflow_dispatch", BOOTSTRAP="true",
                            FOCUSUP_ENABLE_CANDIDATE_PUBLISH="true", **settings)
        deploy = context(**settings)
        rollback = context("workflow_dispatch", **settings, **PRIOR)
        for command in ("preflight", "deploy", "rollback"):
            with self.subTest(command=command), self.assertRaises(GateError):
                config(candidate, command=command)
        with self.assertRaises(GateError):
            config(deploy, command="rollback")
        with self.assertRaises(GateError):
            config(rollback, command="deploy")
        self.assertEqual(config(deploy, command="preflight"), config(deploy, command="deploy"))
        self.assertEqual(config(rollback, command="preflight"), config(rollback, command="rollback"))

    def test_explicit_rollback_requires_production_flag_and_complete_selection(self):
        with self.assertRaises(PolicyError):
            select_mode(context("workflow_dispatch", FOCUSUP_ENABLE_CANDIDATE_PUBLISH="true", **PRIOR))
        complete = context("workflow_dispatch", FOCUSUP_ENABLE_IMMUTABLE_DEPLOY="true", **PRIOR)
        self.assertEqual(select_mode(complete), "rollback")
        for key in PRIOR:
            with self.subTest(missing=key), self.assertRaises(PolicyError):
                select_mode({**complete, key: ""})

    def test_ambiguous_candidate_and_rollback_is_rejected(self):
        for key, value in PRIOR.items():
            with self.subTest(key=key), self.assertRaises(PolicyError):
                select_mode(context(
                    "workflow_dispatch", BOOTSTRAP="true",
                    FOCUSUP_ENABLE_CANDIDATE_PUBLISH="true",
                    FOCUSUP_ENABLE_IMMUTABLE_DEPLOY="true", **{key: value},
                ))

    def test_push_cannot_request_manual_modes(self):
        for key, value in {"BOOTSTRAP": "true", **PRIOR}.items():
            with self.subTest(key=key), self.assertRaises(PolicyError):
                select_mode(context(FOCUSUP_ENABLE_IMMUTABLE_DEPLOY="true", **{key: value}))

    def test_invalid_context_and_boolean_are_rejected(self):
        for changes in (
            {"GITHUB_REPOSITORY": "example/fork"},
            {"GITHUB_REF": "refs/heads/develop"},
            {"GITHUB_WORKFLOW_REF": WORKFLOW_REF + "-other"},
            {"GITHUB_EVENT_NAME": "pull_request"},
            {"GITHUB_EVENT_NAME": "schedule"},
            {"FOCUSUP_ENABLE_IMMUTABLE_DEPLOY": "TRUE"},
            {"BOOTSTRAP": "yes"},
            {"ACK": "1"},
        ):
            with self.subTest(changes=changes), self.assertRaises(PolicyError):
                select_mode(context(**changes))

    def test_cli_reports_mode_and_rejects_wrong_publication_path(self):
        candidate = context("workflow_dispatch", BOOTSTRAP="true",
                            FOCUSUP_ENABLE_CANDIDATE_PUBLISH="true")
        cases = (
            ([], context(), 0, "disabled"),
            (["--expect", "candidate"], candidate, 0, "candidate"),
            (["--expect", "deploy"], candidate, 2, ""),
            (["--expect", "deploy"], context(FOCUSUP_ENABLE_IMMUTABLE_DEPLOY="true"), 0, "deploy"),
            (["--expect", "candidate"], context(FOCUSUP_ENABLE_IMMUTABLE_DEPLOY="true"), 2, ""),
            (["--expect", "deploy"], context(), 2, ""),
        )
        for args, env, code, output in cases:
            with self.subTest(args=args, env=env), contextlib.redirect_stdout(io.StringIO()) as out, \
                    contextlib.redirect_stderr(io.StringIO()) as err:
                self.assertEqual(main(args, env), code)
                self.assertEqual(out.getvalue().strip(), output)
                self.assertEqual(bool(err.getvalue()), code != 0)


class PublisherGuardTests(unittest.TestCase):
    def test_publisher_checks_policy_before_external_commands(self):
        # The real shell script is invoked with fake external executables. If a
        # guard regresses, the sentinel records the first dangerous path and fails
        # without executing any external publication command.
        cases = (
            ("deploy", context(), False),
            ("candidate", context(FOCUSUP_ENABLE_CANDIDATE_PUBLISH="true"), False),
            ("candidate", context("workflow_dispatch", BOOTSTRAP="true"), False),
            ("deploy", context("workflow_dispatch", BOOTSTRAP="true",
                               FOCUSUP_ENABLE_CANDIDATE_PUBLISH="true",
                               FOCUSUP_ENABLE_IMMUTABLE_DEPLOY="true"), False),
            ("deploy", context("workflow_dispatch", FOCUSUP_ENABLE_IMMUTABLE_DEPLOY="true", **PRIOR), False),
            ("candidate", context("workflow_dispatch", BOOTSTRAP="true",
                                  FOCUSUP_ENABLE_CANDIDATE_PUBLISH="true"), True),
            ("deploy", context(FOCUSUP_ENABLE_IMMUTABLE_DEPLOY="true"), True),
        )
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            sentinel = root / "unexpected-command"
            git = root / "git"
            git.write_text("#!/bin/sh\nprintf '%s\\n' '" + "a" * 40 + "'\n")
            git.chmod(0o700)
            for command in ("curl", "docker", "cosign", "mktemp"):
                executable = root / command
                executable.write_text('#!/bin/sh\nprintf "%s\\n" "$0" >> "$SENTINEL"\nexit 99\n')
                executable.chmod(0o700)
            for argument, selection, authorized in cases:
                with self.subTest(argument=argument, selection=selection):
                    env = {
                        **selection,
                        "PATH": f"{root}:{os.environ['PATH']}",
                        "GITHUB_SHA": "a" * 40,
                        "GITHUB_RUN_ID": "1",
                        "GITHUB_RUN_ATTEMPT": "1",
                        "FOCUSUP_DOCKERHUB_NAMESPACE": "example",
                        "DOCKERHUB_USERNAME": "fixture",
                        "DOCKERHUB_TOKEN": "fixture",
                        "SENTINEL": str(sentinel),
                    }
                    result = subprocess.run(
                        ["bash", "Project/security/deployment/publish.sh", argument],
                        cwd=ROOT, env=env, capture_output=True, text=True, timeout=10,
                    )
                    if authorized:
                        self.assertEqual(result.returncode, 99, result.stderr)
                        self.assertEqual(sentinel.read_text().strip(), str(root / "mktemp"))
                        sentinel.unlink()
                    else:
                        self.assertEqual(result.returncode, 2, result.stderr)
                        self.assertFalse(sentinel.exists())


class WorkflowIsolationTests(unittest.TestCase):
    def test_actual_preflight_step_treats_disabled_push_as_skipped_not_failure(self):
        import textwrap

        text = (ROOT / ".github/workflows/main.yml").read_text()
        preflight = text.split("        id: policy\n        run: |\n", 1)[1].split(
            "\n  publish-candidate:", 1,
        )[0]
        with tempfile.TemporaryDirectory() as temporary:
            output = Path(temporary) / "output"
            summary = Path(temporary) / "summary"
            base = {**context(), "PATH": os.environ["PATH"],
                    "GITHUB_OUTPUT": str(output), "GITHUB_STEP_SUMMARY": str(summary)}
            result = subprocess.run(
                ["bash", "-e", "-c", textwrap.dedent(preflight)],
                cwd=ROOT, env=base, capture_output=True, text=True, timeout=10,
            )
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertEqual(output.read_text(), "mode=disabled\n")
            self.assertIn("production release deliberately disabled", summary.read_text())
            self.assertIn("publication and deployment are skipped", result.stdout)

    def test_workflow_keeps_candidate_and_production_credentials_separate(self):
        text = (ROOT / ".github/workflows/main.yml").read_text()
        preflight, candidate = text.split("  publish-candidate:\n", 1)
        candidate, production = candidate.split("  deploy:\n", 1)
        self.assertIn("mode=$(python3 Project/security/deployment/release_policy.py)", preflight)
        self.assertIn("CI passed. Immutable deployment is disabled", preflight)
        self.assertNotIn("secrets.", preflight)
        self.assertIn("needs: [develop, release-preflight]", candidate)
        self.assertIn("if: needs.release-preflight.outputs.mode == 'candidate'", candidate)
        self.assertIn("environment: release-candidate", candidate)
        self.assertIn("publish.sh candidate", candidate)
        self.assertNotIn("RAILWAY_", candidate)
        self.assertNotIn("railway.py", candidate)
        self.assertIn("environment: production", production)
        self.assertIn("if: needs.release-preflight.outputs.mode == 'deploy' || needs.release-preflight.outputs.mode == 'rollback'", production)
        self.assertIn("publish.sh deploy", production)
        self.assertIn("railway.py deploy", production)
        self.assertIn("railway.py rollback", production)
        self.assertNotIn("publish.sh candidate", production)


if __name__ == "__main__":
    unittest.main()
