import json
import tempfile
import unittest
from pathlib import Path

from check_report import evaluate, main
from prepare_nginx import add_test_proxy


def report(*alerts):
    return {
        "@version": "2.17.1",
        "site": [
            {"@name": "http://127.0.0.1", "alerts": list(alerts)},
            {"@name": "http://127.0.0.1:5167", "alerts": []},
        ],
    }


class ReportPolicyTests(unittest.TestCase):
    def test_healthy_and_low_risk(self):
        self.assertEqual(evaluate(report()), (0, 0))
        self.assertEqual(
            evaluate(report({"riskcode": "0"}, {"riskcode": "1"})), (0, 1)
        )

    def test_medium_high_fail(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "zap-report.json"
            path.write_text(json.dumps(report({"riskcode": "2"}, {"riskcode": "3"})))
            self.assertEqual(main(path), 1)

    def test_fail_closed_when_missing_or_malformed_report(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "zap-report.json"
            self.assertEqual(main(path), 1)
            path.write_text("not json")
            self.assertEqual(main(path), 1)
            path.write_text(json.dumps({"@version": "2.17.1", "site": []}))
            self.assertEqual(main(path), 1)

    def test_both_origins_required(self):
        incomplete = report()
        incomplete["site"].pop()
        with self.assertRaises(ValueError):
            evaluate(incomplete)

    def test_reject_out_of_scope_origin(self):
        for url in [
            "https://www.focusup.ch",
            "http://127.0.0.1:5168",
            "http://127.0.0.1.attacker.invalid",
            "http://127.0.0.1:0",
            "http://user@127.0.0.1",
        ]:
            with self.subTest(url=url), self.assertRaises(ValueError):
                changed = report()
                changed["site"][0]["@name"] = url
                evaluate(changed)

    def test_reject_out_of_scope_alert_instance(self):
        with self.assertRaises(ValueError):
            evaluate(
                report({"riskcode": "2", "instances": [{"uri": "https://example.org"}]})
            )

    def test_reject_unknown_risk(self):
        with self.assertRaises(ValueError):
            evaluate(report({"riskcode": "unknown"}))


class NginxProxyTests(unittest.TestCase):
    def test_keeps_production_headers_and_routes(self):
        original = (
            "server {\n"
            "  listen 80;\n"
            "  add_header X-Content-Type-Options nosniff always;\n"
            "  location / { try_files $uri /index.html; }\n"
            "}\n"
        )
        result = add_test_proxy(original)
        self.assertIn(original.splitlines()[2], result)
        self.assertIn(original.splitlines()[3], result)
        self.assertIn("location /api/", result)
        self.assertIn("location /uploads/", result)
        self.assertEqual(result.count("proxy_pass http://127.0.0.1:5167;"), 2)

    def test_reject_unexpected_production_config(self):
        for original in [
            "http { }",
            "server {\n}\nserver {\n}\n",
            "server {\nlocation /api/ { proxy_pass https://example.org; }\n}\n",
        ]:
            with self.subTest(original=original), self.assertRaises(ValueError):
                add_test_proxy(original)


if __name__ == "__main__":
    unittest.main()
