"""Fail closed for missing/invalid evidence and medium/high ZAP findings."""
from __future__ import annotations

import json
import sys
from pathlib import Path
from urllib.parse import urlsplit


ORIGINS = {("127.0.0.1", 80), ("127.0.0.1", 5167)}


def origin(url: str) -> tuple[str | None, int]:
    parsed = urlsplit(url)
    if parsed.scheme != "http" or parsed.username is not None or parsed.password is not None:
        raise ValueError("Not an allowed local HTTP origin")
    key = (parsed.hostname, parsed.port if parsed.port is not None else 80)
    if key not in ORIGINS:
        raise ValueError("Report contains an out-of-scope origin")
    return key


def evaluate(report: dict) -> tuple[int, int]:
    if not isinstance(report, dict) or not report.get("@version"):
        raise ValueError("Missing ZAP report metadata")
    sites = report["site"]
    if not isinstance(sites, list):
        raise ValueError("Invalid ZAP site list")

    blocked = 0
    warnings = 0
    visited = set()
    for site in sites:
        visited.add(origin(site["@name"]))
        alerts = site["alerts"]
        if not isinstance(alerts, list):
            raise ValueError("Invalid ZAP alerts list")
        for alert in alerts:
            code = str(alert["riskcode"])
            if code not in {"0", "1", "2", "3"}:
                raise ValueError("Invalid ZAP risk code")
            for instance in alert.get("instances", []):
                origin(instance["uri"])
            if code in {"2", "3"}:
                blocked += 1
            elif code == "1":
                warnings += 1
    if visited != ORIGINS:
        raise ValueError("ZAP report does not demonstrate both local origins were scanned")
    return blocked, warnings


def main(path: Path) -> int:
    try:
        report = json.loads(path.read_text(encoding="utf-8"))
        blocked, warnings = evaluate(report)
    except (OSError, ValueError, TypeError, KeyError, AttributeError) as error:
        print(f"DAST evidence invalid: {error}", file=sys.stderr)
        return 1
    print(f"ZAP: {blocked} blocking medium/high alert groups; {warnings} low-risk groups.")
    if blocked:
        print("DAST gate failed. Inspect the uploaded JSON/HTML report.", file=sys.stderr)
    return int(blocked != 0)


if __name__ == "__main__":
    sys.exit(main(Path(sys.argv[1])))
