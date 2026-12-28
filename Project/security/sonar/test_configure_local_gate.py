"""Exercise the admin gate utility without an actual Sonar server or credentials."""

from contextlib import redirect_stdout
import io
import json
import os
from pathlib import Path
import runpy
import unittest
from unittest.mock import patch
from urllib.parse import parse_qs, urlsplit


SCRIPT = Path(__file__).with_name("configure-local-gate.py")
ENV = {
    "SONAR_HOST_URL": "https://127.0.0.1:9000",
    "SONAR_ADMIN_TOKEN": "synthetic-fixture",
    "SONAR_PROJECT_KEY": "fixture-local",
    "SONAR_LOCAL_BRANCH": "main",
}
REQUIRED = {
    "new_violations": ("GT", 0),
    "software_quality_security_rating": ("GT", 1),
    "software_quality_reliability_rating": ("GT", 1),
    "software_quality_maintainability_rating": ("GT", 1),
    "security_hotspots_reviewed": ("LT", 100),
    "new_security_hotspots_reviewed": ("LT", 100),
    "new_coverage": ("LT", 85),
    "new_duplicated_lines_density": ("GT", 3),
}


class FakeReply:
    def __init__(self, payload):
        self.payload = payload

    def __enter__(self):
        return self

    def __exit__(self, *args):
        return False

    def read(self):
        return b"" if self.payload is None else json.dumps(self.payload).encode()


class LocalGateApi:
    """In-memory protocol fixture. No network transport can execute."""

    def __init__(self, conditions=(), exists=True, period=None):
        self.conditions = [dict(row) for row in conditions]
        self.exists = exists
        self.period = period or {"type": "NUMBER_OF_DAYS", "value": "30"}
        self.calls = []

    def open(self, request, timeout):
        url = urlsplit(request.full_url)
        self.calls.append((url.path, request.get_method(), parse_qs(
            url.query if request.data is None else request.data.decode())))
        if url.scheme != "https" or url.hostname != "127.0.0.1" or url.port != 9000:
            raise AssertionError("Request escaped loopback")
        if request.get_header("Authorization") != "Bearer synthetic-fixture":
            raise AssertionError("Unexpected synthetic authentication")
        if timeout != 30:
            raise AssertionError("Unexpected timeout")
        path, method, parameters = self.calls[-1]
        if path == "/api/qualitygates/list":
            return FakeReply({"qualitygates": [{"name": "FocusUp Local Quality"}] if self.exists else []})
        if path == "/api/qualitygates/create":
            self.exists = True
            # This Sonar Community version seeds the built-in no-new-issues
            # condition when a new gate is created. Preserve that condition.
            self.conditions.append({"id": "1", "metric": "new_violations", "op": "GT", "error": "0"})
            return FakeReply(None)
        if path == "/api/qualitygates/show":
            return FakeReply({"conditions": self.conditions})
        if path == "/api/qualitygates/create_condition":
            row = {"id": str(len(self.conditions) + 1), "metric": parameters["metric"][0],
                   "op": parameters["op"][0], "error": parameters["error"][0]}
            self.conditions.append(row)
            return FakeReply(None)
        if path == "/api/qualitygates/update_condition":
            row = next(row for row in self.conditions if row["id"] == parameters["id"][0])
            row.update(op=parameters["op"][0], error=parameters["error"][0])
            return FakeReply(None)
        if path in ("/api/qualitygates/select", "/api/new_code_periods/set"):
            if method != "POST":
                raise AssertionError("Mutation must use POST")
            return FakeReply(None)
        if path == "/api/new_code_periods/show":
            return FakeReply(self.period)
        raise AssertionError(f"Unexpected API path {path}")


class LocalGateSetupTests(unittest.TestCase):
    def run_setup(self, api, env=ENV):
        with patch.dict(os.environ, env, clear=True), patch("urllib.request.build_opener", return_value=api), redirect_stdout(io.StringIO()) as output:
            runpy.run_path(str(SCRIPT), run_name="__main__")
            return json.loads(output.getvalue())

    def test_creates_required_gate_and_selects_exact_project_and_branch(self):
        api = LocalGateApi(exists=False)
        result = self.run_setup(api)
        conditions = {row["metric"]: (row["op"], float(row["error"])) for row in result["qualityGate"]["conditions"]}
        self.assertEqual(conditions, REQUIRED)
        self.assertEqual(result["newCode"], {"type": "NUMBER_OF_DAYS", "value": "30"})
        selections = [params for path, method, params in api.calls if path == "/api/qualitygates/select"]
        self.assertEqual(selections, [{"gateName": ["FocusUp Local Quality"], "projectKey": ["fixture-local"]}])
        periods = [params for path, method, params in api.calls if path == "/api/new_code_periods/set"]
        self.assertEqual(periods, [{"project": ["fixture-local"], "branch": ["main"], "type": ["NUMBER_OF_DAYS"], "value": ["30"]}])

    def test_strengthens_weaker_conditions_and_preserves_stricter_and_extra_controls(self):
        initial = [
            {"id": "1", "metric": "new_coverage", "op": "LT", "error": "80"},
            {"id": "2", "metric": "new_duplicated_lines_density", "op": "GT", "error": "2"},
            {"id": "3", "metric": "software_quality_security_rating", "op": "GT", "error": "2"},
            {"id": "4", "metric": "extra_fixture_metric", "op": "GT", "error": "0"},
        ]
        api = LocalGateApi(initial)
        result = self.run_setup(api)
        conditions = {row["metric"]: (row["op"], float(row["error"])) for row in result["qualityGate"]["conditions"]}
        self.assertEqual(conditions["new_coverage"], ("LT", 85))
        self.assertEqual(conditions["new_duplicated_lines_density"], ("GT", 2))
        self.assertEqual(conditions["software_quality_security_rating"], ("GT", 1))
        self.assertEqual(conditions["extra_fixture_metric"], ("GT", 0))
        # Running again is idempotent for quality-gate conditions.
        api.calls.clear()
        self.run_setup(api)
        self.assertFalse(any(path.endswith(("create_condition", "update_condition")) for path, _, _ in api.calls))

    def test_invalid_host_and_missing_credentials_stop_before_network(self):
        for host in ("https://outside.example.test", "https://user@127.0.0.1:9000", "https://127.0.0.1:9000/path", "https://localhost:9000?query=x"):
            with self.subTest(host=host), patch.dict(os.environ, {**ENV, "SONAR_HOST_URL": host}, clear=True), patch("urllib.request.build_opener") as opener:
                with self.assertRaises(SystemExit):
                    runpy.run_path(str(SCRIPT), run_name="__main__")
                opener.assert_not_called()
        with patch.dict(os.environ, {"SONAR_HOST_URL": ENV["SONAR_HOST_URL"]}, clear=True), patch("urllib.request.build_opener") as opener:
            with self.assertRaises(SystemExit):
                runpy.run_path(str(SCRIPT), run_name="__main__")
            opener.assert_not_called()

    def test_different_operator_and_unconfirmed_period_are_not_treated_as_success(self):
        wrong_operator = LocalGateApi([{"id": "1", "metric": "new_coverage", "op": "GT", "error": "85"}])
        with self.assertRaisesRegex(SystemExit, "different comparison"):
            self.run_setup(wrong_operator)
        self.assertFalse(any(path == "/api/qualitygates/select" for path, _, _ in wrong_operator.calls))

        wrong_period = LocalGateApi(period={"type": "NUMBER_OF_DAYS", "value": "90"})
        with self.assertRaisesRegex(SystemExit, "not confirmed"):
            self.run_setup(wrong_period)


if __name__ == "__main__":
    unittest.main()
