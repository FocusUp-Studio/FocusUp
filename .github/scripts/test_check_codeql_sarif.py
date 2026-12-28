import importlib.util
import json
import tempfile
import unittest
from pathlib import Path

spec = importlib.util.spec_from_file_location(
    "codeql_gate", Path(__file__).with_name("check-codeql-sarif.py")
)
gate = importlib.util.module_from_spec(spec)
spec.loader.exec_module(gate)


def report(severity=None, tags=None, level="warning"):
    properties = {}
    if severity is not None:
        properties["security-severity"] = severity
    if tags is not None:
        properties["tags"] = tags
    return {
        "version": "2.1.0",
        "runs": [
            {
                "tool": {
                    "driver": {
                        "name": "CodeQL",
                        "rules": [{"id": "example", "properties": properties}],
                    }
                },
                "invocations": [{"executionSuccessful": True}],
                "results": [{"ruleId": "example", "level": level}],
            }
        ],
    }


class GateTests(unittest.TestCase):
    def test_boundary_and_critical(self):
        for severity, expected in [("6.9", 0), ("7.0", 1), ("9.8", 1)]:
            with self.subTest(severity=severity):
                self.assertEqual(gate.evaluate(report(severity, ["security"])), (1, expected))

    def test_nonsecurity_error_and_warning(self):
        self.assertEqual(gate.evaluate(report(level="warning")), (1, 0))
        self.assertEqual(gate.evaluate(report(level="error")), (1, 1))
        default = report()
        rule = default["runs"][0]["tool"]["driver"]["rules"][0]
        rule["defaultConfiguration"] = {"level": "error"}
        del default["runs"][0]["results"][0]["level"]
        self.assertEqual(gate.evaluate(default), (1, 1))

    def test_security_without_severity_fails_closed(self):
        with self.assertRaises(gate.InvalidSarif):
            gate.evaluate(report(tags=["security"]))
        with self.assertRaises(gate.InvalidSarif):
            gate.evaluate(report(tags=["external/cwe/cwe-079"]))

    def test_invalid_severity(self):
        for value in ["NaN", "Infinity", "-1", "11", True, "missing"]:
            with self.subTest(value=value), self.assertRaises(gate.InvalidSarif):
                gate.evaluate(report(value, ["security"]))

    def test_empty_valid_run(self):
        data = report("9", ["security"])
        data["runs"][0]["results"] = []
        self.assertEqual(gate.evaluate(data), (0, 0))

    def test_unknown_rule_and_failed_scan(self):
        data = report("9", ["security"])
        data["runs"][0]["results"][0]["ruleId"] = "unknown"
        with self.assertRaises(gate.InvalidSarif):
            gate.evaluate(data)
        data = report("9", ["security"])
        data["runs"][0]["invocations"][0]["executionSuccessful"] = False
        with self.assertRaises(gate.InvalidSarif):
            gate.evaluate(data)

    def test_extensions(self):
        data = report("7.5", ["security"])
        tool = data["runs"][0]["tool"]
        tool["extensions"] = [{"rules": tool["driver"].pop("rules")}]
        self.assertEqual(gate.evaluate(data), (1, 1))

    def test_missing_file_and_multiple_reports(self):
        with tempfile.TemporaryDirectory() as directory:
            with self.assertRaises(gate.InvalidSarif):
                gate.evaluate_directory(directory)
            Path(directory, "one.sarif").write_text(json.dumps(report("7", ["security"])))
            Path(directory, "two.sarif").write_text(json.dumps(report("2", ["security"])))
            self.assertEqual(gate.evaluate_directory(directory), (2, 1))

    def test_missing_results_and_invalid_version(self):
        data = report("9")
        del data["runs"][0]["results"]
        with self.assertRaises(gate.InvalidSarif):
            gate.evaluate(data)
        with self.assertRaises(gate.InvalidSarif):
            gate.evaluate({"version": "1.0", "runs": []})


if __name__ == "__main__":
    unittest.main()
