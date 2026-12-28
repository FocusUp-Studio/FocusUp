"""End-to-end sanitized evidence export from a synthetic local Sonar response."""

from contextlib import redirect_stdout
from http.client import HTTPMessage
import importlib.util
import io
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
from urllib.error import HTTPError


spec = importlib.util.spec_from_file_location("sonar_export", Path(__file__).with_name("run-ci-evaluation.py"))
sonar = importlib.util.module_from_spec(spec)
spec.loader.exec_module(sonar)


class EvidenceExportTests(unittest.TestCase):
    def test_export_binds_revision_and_retains_only_allowed_coverage_and_finding_fields(self):
        revision = "a" * 40
        condition = []
        for metric, (operator, threshold) in sonar.REQUIRED_CONDITIONS.items():
            condition.append({"metricKey": metric, "status": "OK", "actualValue": "1", "comparator": operator,
                              "errorThreshold": str(threshold), "message": "private sentinel"})
        calls = []

        def api(path, **parameters):
            calls.append((path, parameters))
            self.assertEqual(parameters.get("token"), "fixture-only")
            if path == "/api/ce/task":
                return {"task": {"id": "task-1", "componentKey": sonar.PROJECT, "status": "SUCCESS", "analysisId": "analysis-1"}}
            if path == "/api/project_analyses/search":
                return {"analyses": [{"key": "analysis-1", "revision": revision}]}
            if path == "/api/qualitygates/project_status":
                self.assertEqual(parameters["analysisId"], "analysis-1")
                return {"projectStatus": {"status": "OK", "conditions": condition, "ignoredConditions": False}}
            if path == "/api/metrics/search":
                return {"metrics": [{"key": "line_coverage"}, {"key": "uncovered_lines"}, {"key": "private_metric"}]}
            if path == "/api/measures/component":
                self.assertEqual(parameters["metricKeys"], "line_coverage,uncovered_lines")
                return {"component": {"measures": [{"metric": "line_coverage", "value": "83.3"},
                                                  {"metric": "uncovered_lines", "value": "1"},
                                                  {"metric": "private_metric", "value": "private sentinel"}]}}
            if path == "/api/webservices/list":
                return {"webServices": [{"path": "api/issues", "actions": [{"key": "search", "params": [{"key": "components"}]}]}]}
            if path == "/api/issues/search":
                self.assertEqual(parameters["components"], sonar.PROJECT)
                return {"paging": {"total": 1}, "issues": [{"component": sonar.PROJECT + ":Project/example.cs",
                    "rule": "csharpsquid:S100", "line": 1, "status": "OPEN", "message": "private sentinel", "impacts": []}]}
            if path == "/api/hotspots/search":
                return {"paging": {"total": 0}, "hotspots": []}
            if path == "/api/measures/component_tree":
                self.assertEqual(parameters["qualifiers"], "FIL")
                return {"paging": {"total": 1}, "components": [{"key": sonar.PROJECT + ":Project/example.cs",
                    "measures": [{"metric": "line_coverage", "value": "83.3"}, {"metric": "uncovered_lines", "value": "1"},
                                 {"metric": "private_metric", "value": "private sentinel"}]}]}
            raise AssertionError(f"Unexpected API call {path}")

        with tempfile.TemporaryDirectory() as temporary, patch.object(sonar, "api", side_effect=api), redirect_stdout(io.StringIO()):
            root = Path(temporary)
            metadata = root / "report-task.txt"
            metadata.write_text(f"projectKey={sonar.PROJECT}\nserverUrl={sonar.HOST}\nceTaskId=task-1\n")
            self.assertTrue(sonar.export_reports(root, "fixture-only", 0, revision, metadata))
            reports = {p.stem: json.loads(p.read_text()) for p in root.glob("*.json")}
            self.assertEqual(reports["analysis"]["revision"], revision)
            self.assertEqual(reports["coverage-by-file"], {"total": 1, "files": [
                {"path": "Project/example.cs", "measures": {"line_coverage": "83.3", "uncovered_lines": "1"}}]})
            self.assertEqual(reports["issues"]["findings"][0]["rule"], "csharpsquid:S100")
            self.assertNotIn("private sentinel", json.dumps(reports))
            self.assertNotIn("fixture-only", json.dumps(reports))
            self.assertEqual(reports["hotspots"]["total"], 0)
            self.assertTrue(reports["evaluation-status"]["passed"])
            self.assertEqual(len(calls), 9)

    def test_real_transport_adapter_rejects_bad_path_and_never_echoes_http_error_body(self):
        with patch.object(sonar.OPENER, "open") as send:
            for path in ("https://outside.example.test", "/api//settings", "/invalid"):
                with self.assertRaises(ValueError):
                    sonar.api(path)
            send.assert_not_called()
        error = HTTPError(sonar.HOST + "/api/private", 403, "reason", HTTPMessage(), io.BytesIO(b"private body"))
        with patch.object(sonar.OPENER, "open", side_effect=error):
            with self.assertRaises(sonar.SonarHttpError) as caught:
                sonar.api("/api/private", token="fixture-only")
        self.assertEqual(caught.exception.status, 403)
        self.assertNotIn("private body", str(caught.exception))


if __name__ == "__main__":
    unittest.main()
