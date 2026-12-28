#!/usr/bin/env python3
"""Bounded, read-only verification of readiness and the baked release revision."""
from __future__ import annotations

import argparse
import json
import re
import sys
import urllib.error
import urllib.parse
import urllib.request
from dataclasses import dataclass
from html.parser import HTMLParser

API_ORIGIN = "https://focusup-api.up.railway.app"
WEB_ORIGIN = "https://www.focusup.ch"
SHA = re.compile(r"^[0-9a-f]{40}$")
VERSION = re.compile(r"^[A-Za-z0-9.+-]{1,80}$")


class SmokeFailure(RuntimeError):
    pass


@dataclass(frozen=True)
class Response:
    status: int
    headers: dict[str, str]
    content: bytes


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args, **kwargs):
        return None


def fetch(url: str, method: str = "GET", headers: dict | None = None) -> Response:
    """Only caller-validated origins. Never follow redirects, send auth or log response data."""
    opener = urllib.request.build_opener(NoRedirect())
    request = urllib.request.Request(
        url, method=method, headers={"Cache-Control": "no-cache", **(headers or {})}
    )
    try:
        try:
            response = opener.open(request, timeout=10)
        except urllib.error.HTTPError as error:
            response = error
        with response:
            body = response.read(4 * 1024 * 1024 + 1)
            if len(body) > 4 * 1024 * 1024:
                raise SmokeFailure("Response exceeds smoke-test limit")
            return Response(response.code, {k.lower(): v for k, v in response.headers.items()}, body)
    except (urllib.error.URLError, OSError) as error:
        raise SmokeFailure("Unreachable smoke-test endpoint") from error


def validate_origins(frontend: str, backend: str, production: bool):
    if production:
        if (frontend, backend) != (WEB_ORIGIN, API_ORIGIN):
            raise SmokeFailure("Production origins must match reviewed deployment configuration")
        return
    for origin in (frontend, backend):
        url = urllib.parse.urlsplit(origin)
        if (url.scheme != "http" or url.hostname != "127.0.0.1" or not url.port
            or url.path or url.query or url.fragment or url.username or url.password
            or origin != f"http://127.0.0.1:{url.port}"):
            raise SmokeFailure("Local smoke endpoints must be literal IPv4 loopback origins")


def require(condition: bool, message: str):
    if not condition:
        raise SmokeFailure(message)


def assert_health(response: Response, revision: str, version: str, production: bool, component: str):
    require(response.status == 200, f"{component}: health is not HTTP 200")
    require(response.headers.get("content-type", "").startswith("application/json"),
            f"{component}: health did not return JSON")
    require("no-store" in response.headers.get("cache-control", "").lower(),
            f"{component}: health response is cacheable")
    if production:
        require(bool(response.headers.get("strict-transport-security")), f"{component}: HSTS missing")
    try:
        identity = json.loads(response.content)
    except (ValueError, UnicodeError) as error:
        raise SmokeFailure(f"{component}: malformed health JSON") from error
    require(identity == {"status": "ok", "revision": revision, "version": version},
            f"{component}: readiness or baked release identity mismatch")


class AssetParser(HTMLParser):
    def __init__(self):
        super().__init__()
        self.asset = None

    def handle_starttag(self, tag, attrs):
        attrs = dict(attrs)
        path = attrs.get("src") or ""
        if (tag == "script" and attrs.get("type") == "module"
            and re.fullmatch(r"/assets/[A-Za-z0-9._/-]+\.js", path)
            and ".." not in path.split("/")):
            self.asset = path


def check(frontend: str, backend: str, revision: str, version: str, production: bool, request=fetch):
    validate_origins(frontend, backend, production)
    require(bool(SHA.fullmatch(revision)), "A complete lowercase 40-character commit is required")
    require(bool(VERSION.fullmatch(version)), "A release version is required")

    assert_health(request(backend + "/health"), revision, version, production, "backend")
    assert_health(request(frontend + "/health"), revision, version, production, "frontend")
    page = request(frontend + "/")
    require(page.status == 200 and "text/html" in page.headers.get("content-type", ""),
            "Frontend document unavailable")
    require("script-src 'self'" in page.headers.get("content-security-policy", ""),
            "Frontend CSP missing expected script policy")
    require(page.headers.get("x-content-type-options") == "nosniff", "Frontend nosniff header missing")
    parser = AssetParser()
    try:
        parser.feed(page.content.decode("utf-8"))
    except UnicodeError as error:
        raise SmokeFailure("Frontend HTML encoding invalid") from error
    require(parser.asset is not None, "Frontend module asset missing")
    asset = request(frontend + parser.asset)
    require(asset.status == 200 and "javascript" in asset.headers.get("content-type", "").lower()
            and bool(asset.content), "Frontend module asset unavailable")
    unauthorized = request(backend + "/api/auth/me")
    require(unauthorized.status == 401, "Authenticated API unexpectedly responded to anonymous request")
    require("no-store" in unauthorized.headers.get("cache-control", ""), "API no-store header missing")
    require(unauthorized.headers.get("x-content-type-options") == "nosniff", "API nosniff header missing")
    if production:
        require(bool(unauthorized.headers.get("strict-transport-security")), "API HSTS missing")
    allowed = request(
        backend + "/api/auth/me", "OPTIONS", {
            "Origin": WEB_ORIGIN if production else "http://localhost:5173",
            "Access-Control-Request-Method": "GET"
        },
    )
    require(allowed.status in (200, 204), "Expected CORS preflight status missing")
    require(allowed.headers.get("access-control-allow-origin") == (
        WEB_ORIGIN if production else "http://localhost:5173"
    ), "Expected CORS origin not allowed")
    require(allowed.headers.get("access-control-allow-credentials") == "true",
            "CORS credential policy mismatch")
    return True


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    scope = parser.add_mutually_exclusive_group(required=True)
    scope.add_argument("--production", action="store_true")
    scope.add_argument("--local", action="store_true")
    parser.add_argument("--frontend")
    parser.add_argument("--backend")
    parser.add_argument("--revision", required=True)
    parser.add_argument("--version", required=True)
    args = parser.parse_args()
    if args.local and (not args.frontend or not args.backend):
        parser.error("--local requires both loopback origins")
    try:
        check(args.frontend or WEB_ORIGIN, args.backend or API_ORIGIN,
              args.revision, args.version, args.production)
    except (SmokeFailure, ValueError) as error:
        print(f"Smoke gate failed: {error}", file=sys.stderr)
        return 1
    print("Both baked release identities, readiness, frontend static asset, anonymous API and CORS verified.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
