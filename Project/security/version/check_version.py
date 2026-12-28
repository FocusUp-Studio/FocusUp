"""Check version metadata and release tag; fail closed on invalid/missing data."""
import argparse
import json
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

# SemVer 2.0.0: numeric prerelease identifiers cannot start with zero.
SEMVER = re.compile(
    r"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)"
    r"(?:-(?:(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)"
    r"(?:\.(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*))*))?"
    r"(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$"
)


def verify(project: Path, tag: str | None = None) -> str:
    frontend = project / 'Frontend' / 'focusUp'
    package = json.loads((frontend / 'package.json').read_text(encoding='utf-8'))
    lock = json.loads((frontend / 'package-lock.json').read_text(encoding='utf-8'))
    csproj = ET.parse(project / 'Backend' / 'FocusUp' / 'FocusUp.csproj').getroot()
    backend = csproj.findall('./PropertyGroup/Version')
    v = package.get('version')
    if not isinstance(v, str) or SEMVER.fullmatch(v) is None:
        raise ValueError('Frontend version is not valid Semantic Versioning 2.0.0')
    if len(backend) != 1 or backend[0].text != v:
        raise ValueError('Backend Version must match frontend package.json')
    if lock.get('version') != v or lock.get('packages', {}).get('', {}).get('version') != v:
        raise ValueError('Frontend package-lock.json version must match package.json')
    if tag is not None and tag != f'v{v}':
        raise ValueError('Release tag must exactly match v<project version>')
    return v


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--project', type=Path, default=Path(__file__).resolve().parents[2])
    parser.add_argument('--tag')
    args = parser.parse_args()
    try:
        version = verify(args.project, args.tag)
    except (OSError, ValueError, ET.ParseError, TypeError, AttributeError) as exc:
        print(f'Version check failed: {exc}', file=sys.stderr)
        return 1
    print(f'FocusUp version: {version}')
    return 0


if __name__ == '__main__':
    sys.exit(main())
