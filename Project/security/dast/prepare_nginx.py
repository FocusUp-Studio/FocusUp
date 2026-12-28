"""Keep the production Nginx settings and add only local API proxy routes."""
import re
import sys
from pathlib import Path


LOCAL_PROXY = """
    # DAST-only: the real E2E API is in the same loopback network namespace.
    location /api/ {
        proxy_pass http://127.0.0.1:5167;
    }
    location /uploads/ {
        proxy_pass http://127.0.0.1:5167;
    }
"""


def add_test_proxy(config: str) -> str:
    start = list(re.finditer(r"(?m)^\s*server\s*\{[^\S\n]*$", config))
    if len(start) != 1:
        raise ValueError("Expected exactly one server block in production nginx.conf")
    if re.search(r"\blocation\b[^\n{]*\s/(?:api|uploads)(?:/|\s|\{)", config):
        raise ValueError("Production proxy already configured: review DAST setup")
    # Isolated scanner retains its existing loopback port 80.
    config = re.sub(r"(?m)(^\s*listen\s+)8080;", r"\g<1>80;", config)
    pos = start[0].end()
    return config[:pos] + "\n" + LOCAL_PROXY + config[pos:]


if __name__ == "__main__":
    source, output = map(Path, sys.argv[1:])
    output.write_text(add_test_proxy(source.read_text(encoding="utf-8")), encoding="utf-8")
