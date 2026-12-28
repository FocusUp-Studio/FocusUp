import importlib.util
from pathlib import Path
import unittest


spec = importlib.util.spec_from_file_location("check_report", Path(__file__).with_name("check-report.py"))
policy = importlib.util.module_from_spec(spec)
spec.loader.exec_module(policy)
IMAGE_ID = "sha256:" + "a" * 64


def report(*, vulnerabilities=None, licenses=None, secrets=None, packages=True):
    target = {}
    if packages:
        target["Packages"] = [{"Name": "runtime-package"}]
    if vulnerabilities is not None:
        target["Vulnerabilities"] = vulnerabilities
    if licenses is not None:
        target["Licenses"] = licenses
    if secrets is not None:
        target["Secrets"] = secrets
    return {
        "SchemaVersion": 2,
        "ArtifactName": "local-image",
        "ArtifactType": "container_image",
        "Metadata": {
            "ImageID": IMAGE_ID,
            "ImageConfig": {"Env": ["EXAMPLE=not-a-real-secret"]},
            "Layers": [{"CreatedBy": "example"}],
        },
        "Results": [target],
    }


class GateTests(unittest.TestCase):
    def test_vulnerability_gate_does_not_ignore_unfixed_high(self):
        for severity in ("HIGH", "CRITICAL"):
            with self.subTest(severity=severity):
                passed, _ = policy.gate(
                    report(vulnerabilities=[{"Severity": severity, "FixedVersion": ""}]),
                    "vuln",
                    IMAGE_ID,
                )
                self.assertFalse(passed)

    def test_clean_or_medium_vulnerability_reports_pass(self):
        for vulnerabilities in ([], [{"Severity": "MEDIUM"}]):
            with self.subTest(vulnerabilities=vulnerabilities):
                self.assertTrue(policy.gate(report(vulnerabilities=vulnerabilities), "vuln", IMAGE_ID)[0])

    def test_image_identity_mismatch_prevents_gate(self):
        with self.assertRaises(ValueError):
            policy.gate(report(), "vuln", "sha256:" + "b" * 64)

    def test_missing_package_inventory_not_green(self):
        with self.assertRaises(ValueError):
            policy.gate(report(packages=False), "vuln", IMAGE_ID)

    def test_license_report_keeps_review_findings_and_blocks_forbidden(self):
        self.assertTrue(policy.gate(report(licenses=[{"Severity": "HIGH"}, {"Severity": "UNKNOWN"}]), "license", IMAGE_ID)[0])
        self.assertFalse(policy.gate(report(licenses=[{"Severity": "CRITICAL"}]), "license", IMAGE_ID)[0])

    def test_invalid_license_evidence_is_not_green(self):
        for licenses in ([], [{"Severity": "INVALID"}], [{"Category": "notice"}]):
            with self.subTest(licenses=licenses), self.assertRaises(ValueError):
                policy.gate(report(licenses=licenses), "license", IMAGE_ID)

    def test_image_config_and_history_are_removed(self):
        document = report(vulnerabilities=[])
        policy.gate(document, "vuln", IMAGE_ID)
        self.assertEqual(document["Metadata"], {"ImageID": IMAGE_ID})

    def test_secret_report_counts_but_does_not_show_matches(self):
        passed, summary = policy.gate(report(secrets=[{"Match": "not-a-real-secret"}]), "secret", IMAGE_ID)
        self.assertFalse(passed)
        self.assertNotIn("not-a-real-secret", summary)

    def test_sbom_requires_nonempty_cyclonedx(self):
        self.assertTrue(policy.gate({"bomFormat": "CycloneDX", "components": [{"name": "sample"}]}, "sbom")[0])
        with self.assertRaises(ValueError):
            policy.gate({"bomFormat": "CycloneDX"}, "sbom")


if __name__ == "__main__":
    unittest.main()
