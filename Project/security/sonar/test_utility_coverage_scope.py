"""Regression tests for coverage-only scope using a disposable tracked Git tree."""

from pathlib import Path
import subprocess
import tempfile
import unittest

from utility_coverage_scope import test_only_exclusions


class UtilityCoverageScopeTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name).resolve()
        self.python_sources = [
            ".github/scripts/check-codeql-sarif.py",
            "Project/security/coverage/coverage_gate.py",
            "Project/security/deployment/railway.py",
        ]
        self.python_tests = [
            ".github/scripts/test_check_codeql_sarif.py",
            "Project/security/coverage/test_coverage_gate.py",
        ]
        self.node_sources = [
            "Project/Frontend/focusUp/scripts/install-git-hooks.mjs",
            "Project/Frontend/focusUp/scripts/collect-license-notices.mjs",
        ]
        self.node_tests = ["Project/Frontend/focusUp/scripts/install-git-hooks.test.mjs"]
        self.git("init", "-q")
        for path in (self.python_sources + self.python_tests + self.node_sources + self.node_tests
                     + ["Project/Frontend/focusUp/src/example.test.ts", "unrelated/test_outside.py"]):
            self.track(path)
        # Untracked test-looking names must never affect the scanner property.
        (self.root / "Project/security/coverage/test_untracked.py").write_text("# untracked")

    def git(self, *args):
        return subprocess.check_output(["git", "-C", str(self.root), *args])

    def track(self, name):
        file = self.root / name
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_text("# fixture only\n")
        self.git("add", "--", name)

    def exclusions(self, python_sources=None, python_tests=None, node_sources=None, node_tests=None):
        python = self.git("ls-files", "-z", "--", ".github/scripts/*.py", "Project/security/**/*.py")
        node = self.git("ls-files", "-z", "--", "Project/Frontend/focusUp/scripts/*.mjs")
        return test_only_exclusions(
            self.root, python, node,
            self.python_sources if python_sources is None else python_sources,
            self.python_tests if python_tests is None else python_tests,
            self.node_sources if node_sources is None else node_sources,
            self.node_tests if node_tests is None else node_tests,
        )

    def test_only_exact_tracked_executed_utility_tests_are_excluded(self):
        actual = self.exclusions().split(",")
        self.assertEqual(actual, sorted(self.python_tests + self.node_tests))
        self.assertTrue(set(actual).isdisjoint(self.python_sources + self.node_sources))
        self.assertFalse(any("*" in item or "?" in item for item in actual))
        self.assertNotIn("Project/security/coverage/test_untracked.py", actual)
        self.assertNotIn("unrelated/test_outside.py", actual)

    def test_missing_production_or_a_test_promoted_from_source_fails_closed(self):
        with self.assertRaisesRegex(ValueError, "partition differs"):
            self.exclusions(python_sources=self.python_sources[:-1])
        with self.assertRaisesRegex(ValueError, "partition differs"):
            self.exclusions(node_sources=self.node_sources[:-1],
                            node_tests=self.node_tests + self.node_sources[-1:])
        with self.assertRaisesRegex(ValueError, "partition differs"):
            self.exclusions(python_tests=self.python_tests[:-1])
        with self.assertRaisesRegex(ValueError, "partition differs"):
            self.exclusions(python_tests=self.python_tests + self.python_tests)

    def test_new_tracked_utility_requires_measurement_not_exclusion(self):
        production = "Project/security/coverage/new_policy.py"
        self.track(production)
        with self.assertRaisesRegex(ValueError, "partition differs"):
            self.exclusions(python_tests=self.python_tests + [production])
        actual = self.exclusions(python_sources=self.python_sources + [production])
        self.assertNotIn(production, actual.split(","))

    def test_nonliteral_path_cannot_inject_an_additional_exclusion(self):
        # Commas are legal Git filenames on CI Linux but delimit Sonar patterns.
        injected = "Project/security/coverage/test_injected,all.py"
        self.track(injected)
        with self.assertRaisesRegex(ValueError, "literal coverage pattern"):
            self.exclusions(python_tests=self.python_tests + [injected])


if __name__ == "__main__":
    unittest.main()
