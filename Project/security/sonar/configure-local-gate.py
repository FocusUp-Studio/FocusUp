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
# Fail closed instead of changing an independently maintained gate's conditions.
existing = {entry['metric']: (entry['op'], str(entry['error'])) for entry in call('qualitygates/show', name=name)['conditions']}
if any(conditions.get(metric) != value for metric, value in existing.items()):
    sys.exit('Existing local gate differs from the documented policy. Review it manually; no condition was removed or weakened.')
for metric, (operator, limit) in conditions.items():
    if metric not in existing:
        call('qualitygates/create_condition', 'POST', gateName=name, metric=metric, op=operator, error=limit)
call('qualitygates/select', 'POST', gateName=name, projectKey=project)
# Rolling baseline is explicitly defined. Keep the independent per-language coverage checks.
call('new_code_periods/set', 'POST', project=project, type='NUMBER_OF_DAYS', value='30')
print(json.dumps({'qualityGate': call('qualitygates/show', name=name),
                  'newCode': call('new_code_periods/show', project=project)}, indent=2))
