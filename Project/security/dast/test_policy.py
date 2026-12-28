import json
import os
import shutil
import subprocess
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


class SandboxNamingTests(unittest.TestCase):
    def test_docker_build_tag_is_lowercase_when_mktemp_uses_mixed_case(self):
        # Run the real shell entrypoint up to its build call, with a fake
        # mktemp/Git/Docker. No containers or networks are used in this test.
        here = Path(__file__).resolve().parent
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            project = root / "Project"
            dast = project / "security/dast"
            frontend = project / "Frontend/focusUp"
            dast.mkdir(parents=True)
            (frontend / "dist").mkdir(parents=True)
            (frontend / "dist/index.html").write_text("<html>test</html>")
            (frontend / "nginx.conf").write_text("server {\n  listen 80;\n}\n")
            for name in ("run.sh", "prepare_nginx.py"):
                shutil.copyfile(here / name, dast / name)
            bin_dir = root / "bin"
            bin_dir.mkdir()
            scratch = root / "tmp.AbCd123"
            scratch.mkdir()
            scripts = {
                "mktemp": '#!/bin/sh\nprintf "%s\\n" "$TEST_SCRATCH"\n',
                "git": '#!/bin/sh\ntar -cf - --files-from /dev/null\n',
                "docker": '#!/bin/sh\nif [ "$1" = build ]; then\n  printf "%s\\n" "$@" > "$TEST_BUILD_ARGS"\n  exit 42\nfi\n',
            }
            for name, script in scripts.items():
                tool = bin_dir / name
                tool.write_text(script)
                tool.chmod(0o755)
            args_file = root / "build-args"
            env = dict(os.environ, PATH=f"{bin_dir}:{os.environ['PATH']}",
                       TEST_SCRATCH=str(scratch), TEST_BUILD_ARGS=str(args_file),
                       DAST_REPORT_DIR=str(root / "reports"))
            result = subprocess.run(["bash", str(dast / "run.sh")], env=env,
                                    capture_output=True, text=True, timeout=10)
            self.assertEqual(result.returncode, 42, result.stderr)
            args = args_file.read_text().splitlines()
            self.assertEqual(args[args.index("--tag") + 1], "focusup-dast-tmpabcd123:local")



if __name__ == "__main__":
    unittest.main()
