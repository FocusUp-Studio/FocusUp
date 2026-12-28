#!/usr/bin/env python3
"""Admin-only local Sonar gate setup; no source upload or credential persistence."""
import json
import os
import sys
from urllib.parse import urlencode, urlsplit
from urllib.request import Request, build_opener, ProxyHandler, HTTPRedirectHandler
from urllib.error import HTTPError

host = os.environ.get('SONAR_HOST_URL', 'http://127.0.0.1:9000').rstrip('/')
url = urlsplit(host)
if url.scheme not in ('http', 'https') or url.hostname not in ('localhost', '127.0.0.1', '::1') or url.username or url.password or url.path or url.query or url.fragment:
    sys.exit('This utility can only configure a private loopback SonarQube instance.')
admin_token = os.environ.get('SONAR_ADMIN_TOKEN')
project = os.environ.get('SONAR_PROJECT_KEY')
if not admin_token or not project:
    sys.exit('Set SONAR_ADMIN_TOKEN and SONAR_PROJECT_KEY in the current shell; do not commit credentials.')
class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


# Never send a loopback admin credential through a proxy or HTTP redirect.
opener = build_opener(ProxyHandler({}), NoRedirect())
name = 'FocusUp Local Quality'
conditions = {
    'new_violations': ('GT', '0'),
    'software_quality_security_rating': ('GT', '1'),
    'software_quality_reliability_rating': ('GT', '1'),
    'software_quality_maintainability_rating': ('GT', '1'),
    'security_hotspots_reviewed': ('LT', '100'),
    'new_security_hotspots_reviewed': ('LT', '100'),
    'new_coverage': ('LT', '85'),
    'new_duplicated_lines_density': ('GT', '3'),
}

def call(path, method='GET', **parameters):
    query = urlencode(parameters)
    endpoint = host + '/api/' + path
    request = Request(endpoint + ('?' + query if method == 'GET' else ''),
                      data=query.encode() if method == 'POST' else None,
                      method=method, headers={'Authorization': 'Bearer ' + admin_token})
    try:
        with opener.open(request, timeout=30) as reply:
            body = reply.read()
            return json.loads(body) if body else None
    except HTTPError as error:
        raise SystemExit(f'SonarQube API {path} returned {error.code}: {error.read().decode()}') from None

gates = call('qualitygates/list')['qualitygates']
if not any(gate['name'] == name for gate in gates):
    call('qualitygates/create', 'POST', name=name)
# Recent Sonar builds seed new gates with Sonar Way conditions. Keep additional
# conditions, and only introduce or strengthen required limits; never weaken a gate.
existing = {entry['metric']: entry for entry in call('qualitygates/show', name=name)['conditions']}
for metric, (operator, limit) in conditions.items():
    if metric not in existing:
        call('qualitygates/create_condition', 'POST', gateName=name, metric=metric, op=operator, error=limit)
        continue
    entry = existing[metric]
    if entry['op'] != operator:
        sys.exit(f'Existing {metric} uses a different comparison. Review the local gate; no condition was weakened.')
    old_limit = float(entry['error'])
    new_limit = float(limit)
    strengthens = (operator == 'GT' and new_limit < old_limit) or (operator == 'LT' and new_limit > old_limit)
    if strengthens:
        call('qualitygates/update_condition', 'POST', id=entry['id'], metric=metric, op=operator, error=limit)
call('qualitygates/select', 'POST', gateName=name, projectKey=project)
# Rolling baseline is explicitly defined. Keep the independent per-language coverage checks.
# Community projects use their primary local branch. Verify the branch-effective
# period: SHOW without branch may report the inherited global setting instead.
branch = os.environ.get('SONAR_LOCAL_BRANCH', 'main')
call('new_code_periods/set', 'POST', project=project, branch=branch, type='NUMBER_OF_DAYS', value='30')
period = call('new_code_periods/show', project=project, branch=branch)
if period.get('type') != 'NUMBER_OF_DAYS' or str(period.get('value')) != '30':
    sys.exit('New-code period is not confirmed as 30 days for the local main branch.')
print(json.dumps({'qualityGate': call('qualitygates/show', name=name), 'newCode': period}, indent=2))
