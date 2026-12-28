import hashlib
import json
import subprocess
import tempfile
import unittest
from pathlib import Path

from coverage_gate import (
    Count,
    CoverageError,
    FileCoverage,
    Metrics,
    changed_lines,
    comparison_base,
    metric_result,
    parse_lcov,
    parse_opencover,
    verify_scope,
)


class CoverageGateTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        self.source = self.root / "src"
        self.source.mkdir()

    def tearDown(self):
        self.temp.cleanup()

    def test_exact_threshold_not_rounded_up(self):
        self.assertEqual(metric_result(Count(749, 1000), 75, False)["status"], "fail")
        self.assertEqual(metric_result(Count(750, 1000), 75, False)["status"], "pass")
        self.assertEqual(metric_result(Count(), 75, False)["status"], "fail")
        self.assertEqual(metric_result(Count(), 85, True)["status"], "N/A")

    def test_lcov_counts_zero_and_uncovered_branches(self):
        report = self.root / "coverage.info"
        report.write_text(
            "TN:\nSF:src/main.ts\nDA:1,1\nDA:2,0\nLF:2\nLH:1\n"
            "BRDA:1,0,0,1\nBRDA:1,0,1,-\nBRF:2\nBRH:1\nend_of_record\n"
        )
        parsed = parse_lcov(report, self.source)["main.ts"]
        self.assertEqual(parsed.metrics, Metrics(Count(1, 2), Count(1, 2)))
        self.assertEqual(parsed.changed_metrics({1}), Metrics(Count(1, 1), Count(1, 2)))
        self.assertEqual(parsed.changed_metrics({2}), Metrics(Count(0, 1), Count()))
        self.assertEqual(parsed.changed_metrics({42}), Metrics())

    def test_lcov_summary_mismatch_fails(self):
        report = self.root / "coverage.info"
        report.write_text("SF:src/main.ts\nDA:1,0\nLF:1\nLH:1\nBRF:0\nBRH:0\nend_of_record\n")
        with self.assertRaises(CoverageError):
            parse_lcov(report, self.source)

    def test_scope_missing_source_fails_and_declarations_are_exact(self):
        (self.source / "I.cs").write_text("public interface I {}")
        policy = {
            "source_root": "src",
            "unmeasurable_declarations": {
                "I.cs": hashlib.sha256((self.source / "I.cs").read_bytes()).hexdigest()
            },
        }
        self.assertEqual(verify_scope(self.root, policy, {"I.cs", "main.cs"}, {"main.cs"}), ["I.cs"])
        with self.assertRaises(CoverageError):
            verify_scope(self.root, policy, {"I.cs", "main.cs", "new.cs"}, {"main.cs"})
        (self.source / "I.cs").write_text("public interface I { int Get() => 42; }")
        with self.assertRaises(CoverageError):
            verify_scope(self.root, policy, {"I.cs", "main.cs"}, {"main.cs"})
        # If a formerly declaration-only file emits code it is included.
        self.assertEqual(verify_scope(self.root, policy, {"I.cs", "main.cs"}, {"main.cs", "I.cs"}), [])

    def test_opencover_hidden_branch_attributed_to_enclosing_class(self):
        report = self.root / "coverage.xml"

        def summary(hits, lines, branch_hits, branches):
            return f'<Summary visitedSequencePoints="{hits}" numSequencePoints="{lines}" visitedBranchPoints="{branch_hits}" numBranchPoints="{branches}" />'
        report.write_text(
            f'<CoverageSession>{summary(1, 2, 2, 4)}<Modules><Module>'
            '<ModuleName>FocusUp</ModuleName>'
            f'<Files><File uid="1" fullPath="{self.source / "Program.cs"}"/></Files>'
            '<Classes><Class>'
            f'{summary(1, 2, 1, 2)}<FullName>Program</FullName><Methods><Method>'
            '<SequencePoints><SequencePoint vc="1" sl="3" fileid="1"/>'
            '<SequencePoint vc="0" sl="4" fileid="1"/></SequencePoints>'
            '<BranchPoints><BranchPoint vc="1" sl="3" fileid="1"/>'
            '<BranchPoint vc="0" sl="3" fileid="1"/></BranchPoints>'
            '</Method></Methods></Class><Class>'
            f'{summary(0, 0, 1, 2)}<FullName>Program/NestedStateMachine</FullName><Methods/>'
            '</Class></Classes></Module></Modules></CoverageSession>'
        )
        parsed = parse_opencover(report, self.source)["Program.cs"]
        self.assertEqual(parsed.metrics, Metrics(Count(1, 2), Count(2, 4)))
        self.assertEqual(parsed.changed_metrics({3}), Metrics(Count(1, 1), Count(1, 2)))
        report.write_text(report.read_text().replace("Program/NestedStateMachine", "Unknown"))
        with self.assertRaises(CoverageError):
            parse_opencover(report, self.source)

    def test_changed_source_lines_use_git_base_and_exclude_deletions(self):
        def git(*args):
            return subprocess.check_output(["git", "-C", str(self.root), *args], text=True).strip()

        git("init", "-q")
        git("config", "user.name", "Coverage Test")
        git("config", "user.email", "coverage-test@example.invalid")
        file = self.source / "main.ts"
        file.write_text("first\nsecond\nthird\nfourth\n")
        git("add", "src/main.ts")
        git("commit", "-qm", "baseline")
        base = git("rev-parse", "HEAD")
        file.write_text("first\nchanged\nthird\nadded\nlast\n")
        git("add", "src/main.ts")
        git("commit", "-qm", "change")
        head = git("rev-parse", "HEAD")
        self.assertEqual(changed_lines(self.root, base, head, "src/main.ts"), {2, 4, 5})
        self.assertEqual(comparison_base(self.root, None, head), base)
        empty = comparison_base(self.root, "0" * 40, head)
        self.assertEqual(changed_lines(self.root, empty, head, "src/main.ts"), {1, 2, 3, 4, 5})

    def test_policy_thresholds_do_not_drift(self):
        policy = json.loads(Path(__file__).with_name("policy.json").read_text())
        self.assertEqual(policy["frontend"]["overall"], {"lines": 75, "branches": 65})
        self.assertEqual(policy["backend"]["overall"], {"lines": 80, "branches": 75})
        for layer in policy.values():
            self.assertEqual(layer["critical"], {"lines": 95, "branches": 90})
            self.assertEqual(layer["changed"], {"lines": 85, "branches": 80})


if __name__ == "__main__":
    unittest.main()
