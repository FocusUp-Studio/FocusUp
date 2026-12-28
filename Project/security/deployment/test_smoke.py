import json
import unittest
from smoke import API_ORIGIN, WEB_ORIGIN, Response, SmokeFailure, check, validate_origins

REV = "a" * 40
VERSION = "1.2.3"
IDENTITY = {"status": "ok", "revision": REV, "version": VERSION}


def response(status=200, content=b"", **headers):
    return Response(status, {k.replace("_", "-"): v for k, v in headers.items()}, content)


def healthy(identity=IDENTITY):
    return response(200, json.dumps(identity).encode(), content_type="application/json",
                    cache_control="no-store", strict_transport_security="max-age=31536000")


def replies():
    return {
        ("GET", API_ORIGIN + "/health"): healthy(),
        ("GET", WEB_ORIGIN + "/health"): healthy(),
        ("GET", WEB_ORIGIN + "/"): response(200, b'<script type="module" src="/assets/index-abc.js"></script>',
              content_type="text/html", content_security_policy="script-src 'self'", x_content_type_options="nosniff"),
        ("GET", WEB_ORIGIN + "/assets/index-abc.js"): response(200, b"console.log('test')", content_type="application/javascript"),
        ("GET", API_ORIGIN + "/api/auth/me"): response(401, cache_control="no-store", x_content_type_options="nosniff",
                                                            strict_transport_security="max-age=31536000"),
        ("OPTIONS", API_ORIGIN + "/api/auth/me"): response(204, access_control_allow_origin=WEB_ORIGIN,
                                                                 access_control_allow_credentials="true"),
    }


class SmokeTests(unittest.TestCase):
    def run_replies(self, values):
        calls = []

        def request(url, method="GET", headers=None):
            calls.append((method, url))
            if (method, url) not in values:
                self.fail("Unexpected network scope")
            return values[(method, url)]

        check(WEB_ORIGIN, API_ORIGIN, REV, VERSION, True, request)
        self.assertEqual(set(calls), set(replies()))

    def test_pass_for_exact_release(self):
        self.run_replies(replies())

    def test_stale_version_or_revision_or_unready_fails(self):
        for identity in (
            {**IDENTITY, "revision": "b" * 40},
            {**IDENTITY, "version": "1.2.2"},
            {**IDENTITY, "status": "unavailable"},
        ):
            for origin in (API_ORIGIN, WEB_ORIGIN):
                with self.subTest(identity=identity, origin=origin):
                    values = replies()
                    values[("GET", origin + "/health")] = healthy(identity)
                    with self.assertRaises(SmokeFailure):
                        self.run_replies(values)

    def test_non_json_redirect_and_cache_fail(self):
        for health in (
            response(302, location="https://other.example/"),
            response(200, b"<html>", content_type="text/html"),
            response(200, json.dumps(IDENTITY).encode(), content_type="application/json"),
        ):
            values = replies()
            values[("GET", WEB_ORIGIN + "/health")] = health
            with self.assertRaises(SmokeFailure):
                self.run_replies(values)

    def test_missing_asset_or_unauthenticated_api_regression_fails(self):
        values = replies()
        values[("GET", WEB_ORIGIN + "/assets/index-abc.js")] = response(404)
        with self.assertRaises(SmokeFailure):
            self.run_replies(values)
        values = replies()
        values[("GET", API_ORIGIN + "/api/auth/me")] = response(200)
        with self.assertRaises(SmokeFailure):
            self.run_replies(values)

    def test_cors_failure_is_not_green(self):
        values = replies()
        values[("OPTIONS", API_ORIGIN + "/api/auth/me")] = response(204, access_control_allow_origin="*")
        with self.assertRaises(SmokeFailure):
            self.run_replies(values)

    def test_http_scope_rejects_public_local_target_and_unreviewed_production(self):
        with self.assertRaises(SmokeFailure):
            validate_origins("http://127.0.0.1:8080", "https://prod.example", False)
        with self.assertRaises(SmokeFailure):
            validate_origins(WEB_ORIGIN, "https://wrong.example", True)
        validate_origins("http://127.0.0.1:8080", "http://127.0.0.1:8081", False)

    def test_refuses_invalid_commit_before_any_request(self):
        with self.assertRaises(SmokeFailure):
            check(WEB_ORIGIN, API_ORIGIN, "main", VERSION, True, lambda *_: self.fail("No call expected"))


if __name__ == "__main__":
    unittest.main()
