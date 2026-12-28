"""Exercise the real gate entry point using disposable Git and LCOV fixtures.

Fixture coverage represents only the toy source inside each test; it is never
used as evidence for FocusUp application coverage.
"""

from contextlib import redirect_stderr, redirect_stdout
import io
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch

import coverage_gate as gate


class GateEntryPointTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.source_dir = self.root / "src"
        self.source_dir.mkdir()
        self.source = self.source_dir / "main.ts"
        self.source.write_text("export const value = true;\n")
        (self.source_dir / "types.d.ts").write_text("declare const sample: boolean;\n")
        (self.source_dir / "main.spec.ts").write_text("// fixture test\n")
        self.policy = {
            "frontend": {
                "source_root": "src", "critical_files": ["main.ts"], "critical_directories": [],
                "overall": {"lines": 75, "branches": 65},
                "critical": {"lines": 95, "branches": 90},
                "changed": {"lines": 85, "branches": 80},
            }
        }
        (self.root / "policy.json").write_text(json.dumps(self.policy))
        self.git("init", "-q")
        self.git("config", "user.name", "Coverage Fixture")
        self.git("config", "user.email", "fixture@example.invalid")
        self.git("add", "src")
        self.git("commit", "-qm", "baseline")
        self.base = self.git("rev-parse", "HEAD")
        self.source.write_text("export const value = false;\n")
        self.git("add", "src/main.ts")
        self.git("commit", "-qm", "changed source")
        self.report = self.root / "coverage.info"
        self.output = self.root / "result" / "gate.json"
        self.summary = self.root / "step-summary.md"

    def git(self, *args):
        return subprocess.check_output(["git", "-C", str(self.root), *args], text=True).strip()

    def write_report(self, second_branch_hit):
        self.report.write_text(
            "TN:\nSF:src/main.ts\nDA:1,1\nLF:1\nLH:1\nBRDA:1,0,0,1\n"
            f"BRDA:1,0,1,{second_branch_hit}\nBRF:2\nBRH:{1 + bool(second_branch_hit)}\nend_of_record\n"
        )

    def run_gate(self, base=None):
        argv = ["coverage_gate.py", "frontend", "--report", str(self.report),
                "--output", str(self.output), "--base", self.base if base is None else base]
        previous = Path.cwd()
        try:
            os.chdir(self.root)
            with patch.object(gate, "__file__", str(self.root / "coverage_gate.py")), patch("sys.argv", argv), \
                 patch.dict(os.environ, {"GITHUB_STEP_SUMMARY": str(self.summary)}), \
                 redirect_stdout(io.StringIO()) as stdout, redirect_stderr(io.StringIO()) as stderr:
                result = gate.main()
                return result, stdout.getvalue(), stderr.getvalue()
        finally:
            os.chdir(previous)

    def test_real_entry_point_passes_and_writes_json_and_ci_summary(self):
        self.write_report(second_branch_hit=1)
        status, stdout, stderr = self.run_gate()
        self.assertEqual((status, stderr), (0, ""))
        report = json.loads(self.output.read_text())
        self.assertTrue(report["passed"])
        self.assertEqual(report["files"], 1)  # declarations and test fixtures are not product code
        self.assertEqual(report["measured_files"], 1)
        self.assertEqual(report["changed_files"], [
            {"file": "main.ts", "lines": {"covered": 1, "total": 1},
             "branches": {"covered": 2, "total": 2}}])
        self.assertEqual(self.summary.read_text(), stdout.rstrip("\n") + "\n")
        self.assertIn("100.00%", stdout)

    def test_uncovered_changed_branch_fails_without_rounding_or_skipping(self):
        self.write_report(second_branch_hit=0)
        status, stdout, stderr = self.run_gate()
        self.assertEqual((status, stderr), (1, ""))
        report = json.loads(self.output.read_text())
        self.assertFalse(report["passed"])
        self.assertEqual(report["gates"]["changed"]["branches"]["status"], "fail")
        self.assertEqual(report["gates"]["critical"]["branches"]["status"], "fail")
        self.assertIn("| changed | branches | 1/2 | 50.00% | 80% | fail |", stdout)

    def test_no_changed_source_is_na_not_fake_full_coverage(self):
        self.write_report(second_branch_hit=1)
        status, _, _ = self.run_gate(base=self.git("rev-parse", "HEAD"))
        self.assertEqual(status, 0)
        report = json.loads(self.output.read_text())
        self.assertEqual(report["gates"]["changed"]["lines"]["status"], "N/A")
        self.assertIsNone(report["gates"]["changed"]["lines"]["percentage"])
        self.assertEqual(report["changed_files"], [])

    def test_missing_report_invalid_base_and_unmeasured_source_fail_closed(self):
        status, _, error = self.run_gate()
        self.assertEqual(status, 2)
        self.assertIn("could not evaluate", error)
        self.assertFalse(self.output.exists())
        self.write_report(second_branch_hit=1)
        status, _, error = self.run_gate(base="invalid")
        self.assertEqual(status, 2)
        self.assertIn("Invalid comparison base SHA", error)
        self.assertFalse(self.output.exists())
        (self.source_dir / "unmeasured.ts").write_text("export const field = 1;\n")
        self.git("add", "src/unmeasured.ts")
        self.git("commit", "-qm", "unmeasured source")
        status, _, error = self.run_gate()
        self.assertEqual(status, 2)
        self.assertIn("Tracked source missing from coverage", error)
        self.assertFalse(self.output.exists())


if __name__ == "__main__":
    unittest.main()
