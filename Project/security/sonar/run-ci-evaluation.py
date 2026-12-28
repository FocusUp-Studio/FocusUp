#!/usr/bin/env python3
"""Evaluate only the disposable, private SonarQube service on the CI runner.

Report files use an explicit field allowlist; no raw scanner logs, raw Web API
responses, source snippets, credential-looking messages or coverage XML leave
this runner. The first analysis has no previous Sonar snapshot, so an
unassessed new-code condition cannot masquerade as a passing quality gate.
"""
from __future__ import annotations

import base64
from http.client import RemoteDisconnected, IncompleteRead
import json
import os
import re
import secrets
import subprocess
import sys
import tempfile
import time
import xml.etree.ElementTree as ET
from pathlib import Path, PurePosixPath
from urllib.error import HTTPError, URLError
from urllib.parse import urlencode
from urllib.request import HTTPRedirectHandler, ProxyHandler, Request, build_opener

HOST = 'http://127.0.0.1:19000'
PROJECT = 'focusup-local-ci'
ROOT = Path(__file__).resolve().parents[3]
REQUIRED_CONDITIONS = {
    'software_quality_security_rating': ('GT', 1),
    'software_quality_reliability_rating': ('GT', 1),
    'software_quality_maintainability_rating': ('GT', 1),
    'security_hotspots_reviewed': ('LT', 100),
    'new_violations': ('GT', 0),
    'new_security_hotspots_reviewed': ('LT', 100),
    'new_coverage': ('LT', 85),
    'new_duplicated_lines_density': ('GT', 3),
}
REQUIRED = frozenset(REQUIRED_CONDITIONS)
METRICS = REQUIRED | frozenset({
    'ncloc', 'coverage', 'line_coverage', 'branch_coverage', 'lines_to_cover',
    'uncovered_lines', 'conditions_to_cover', 'uncovered_conditions',
    'new_line_coverage', 'new_branch_coverage', 'new_lines_to_cover',
    'duplicated_lines_density', 'security_hotspots', 'software_quality_security_issues',
    'software_quality_reliability_issues', 'software_quality_maintainability_issues',
    'bugs', 'vulnerabilities', 'code_smells',
})


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


OPENER = build_opener(ProxyHandler({}), NoRedirect())


class SonarHttpError(RuntimeError):
    def __init__(self, path: str, status: int):
        super().__init__(f'{path}: HTTP {status}')
        self.status = status
        self.path = path


def api(path: str, *, token: str | None = None, basic: str | None = None,
        method: str = 'GET', request_timeout: float = 30, **parameters):
    if not path.startswith('/api/') or '//' in path:
        raise ValueError('Invalid API path')
    query = urlencode(parameters)
    url = HOST + path + ('?' + query if method == 'GET' and query else '')
    headers = {}
    if token:
        headers['Authorization'] = 'Bearer ' + token
    if basic:
        headers['Authorization'] = 'Basic ' + base64.b64encode(basic.encode()).decode()
    req = Request(url, method=method, headers=headers,
                  data=query.encode() if method == 'POST' else None)
    try:
        with OPENER.open(req, timeout=request_timeout) as reply:
            content = reply.read()
            return json.loads(content) if content else None
    except HTTPError as error:
        # Never print a raw HTTP response (it may contain sensitive data).
        raise SonarHttpError(path, error.code) from None


def wait_ready(expected: str, *, timeout_seconds: float = 360,
               max_attempts: int = 180, interval: float = 2) -> dict:
    # The relay may accept TCP before Java's HTTP service listens. Retry only
    # transient startup transport failures; never hide invalid API responses.
    deadline = time.monotonic() + timeout_seconds
    for attempt in range(max_attempts):
        remaining = deadline - time.monotonic()
        if remaining <= 0:
            break
        if attempt % 10 == 0:
            # The container may exit during bootstrap. Fail without dumping logs or API bodies.
            running = subprocess.run(['docker', 'inspect', '--format', '{{.State.Running}}',
                                      'focusup-sonar-evaluation'], capture_output=True, text=True, check=False,
                                     timeout=min(5, remaining))
            if running.returncode != 0 or running.stdout.strip() != 'true':
                raise RuntimeError('Disposable SonarQube container exited during startup')
        try:
            result = api('/api/system/status', request_timeout=max(0.1, min(3, deadline - time.monotonic())))
        except SonarHttpError as error:
            if error.status not in (429, 502, 503, 504):
                raise
        except (URLError, TimeoutError, RemoteDisconnected, IncompleteRead,
                ConnectionResetError, ConnectionAbortedError, BrokenPipeError, EOFError):
            # Connection refused/reset/closed while the private listener initializes.
            pass
        else:
            if not isinstance(result, dict) or result.get('status') not in (
                    'UP', 'STARTING', 'DOWN', 'RESTARTING', 'DB_MIGRATION_RUNNING'):
                raise RuntimeError('Unexpected SonarQube readiness response')
            if result['status'] == 'UP':
                if result.get('version') != expected:
                    raise RuntimeError('Unexpected SonarQube version')
                return result
        remaining = deadline - time.monotonic()
        if remaining > 0:
            time.sleep(min(interval, remaining))
    raise RuntimeError('Disposable SonarQube did not become ready within its startup deadline')


def mask(value: str):
    # GitHub Actions consumes this command; subsequent accidental output is masked.
    print('::add-mask::' + value, flush=True)


def save(directory: Path, name: str, data):
    path = directory / name
    path.write_text(json.dumps(data, indent=2, ensure_ascii=True) + '\n', encoding='utf-8')


def numeric(value):
    """Only finite, nonnegative numeric metric values can leave the local API."""
    text = str(value)
    if not re.fullmatch(r'[0-9]+(?:\.[0-9]+)?', text):
        raise ValueError('Unexpected non-numeric metric value')
    return text


def identifier(value, *, limit=150):
    text = str(value)
    if len(text) > limit or not re.fullmatch(r'[A-Za-z0-9_:.-]+', text):
        raise ValueError('Unexpected identifier')
    return text


def component_path(component: str):
    prefix = PROJECT + ':'
    if component == PROJECT:
        return '(project)'
    if not component.startswith(prefix):
        raise ValueError('Unexpected project scope in finding')
    path = component[len(prefix):]
    relative = PurePosixPath(path)
    if relative.is_absolute() or '..' in relative.parts or len(path) > 512 or not re.fullmatch(r'[A-Za-z0-9_./ ()+@\-]+', path):
        raise ValueError('Unexpected component path')
    return relative.as_posix()


def sanitize_finding(row: dict, hotspot=False):
    result = {'rule': identifier(row['ruleKey' if hotspot else 'rule']),
              'path': component_path(row['component']), 'line': row.get('line'),
              'status': identifier(row['status'] if hotspot else (row.get('issueStatus') or row['status']))}
    if result['line'] is not None and (not isinstance(result['line'], int) or result['line'] < 1):
        raise ValueError('Invalid finding line')
    # No dynamic issue message, excerpt, author, assignee, comments, flows, or keys.
    if hotspot:
        result['probability'] = identifier(row['vulnerabilityProbability'])
        if row.get('resolution'):
            result['resolution'] = identifier(row['resolution'])
    else:
        result['impacts'] = [{'quality': identifier(x['softwareQuality']),
                              'severity': identifier(x['severity'])} for x in row.get('impacts', [])]
        if row.get('type'):
            result['type'] = identifier(row['type'])
    return result


FILE_COVERAGE_METRICS = frozenset({'ncloc', 'coverage', 'line_coverage', 'branch_coverage',
                                  'lines_to_cover', 'uncovered_lines',
                                  'conditions_to_cover', 'uncovered_conditions'})


def sanitize_coverage_file(row, available):
    path = component_path(row['key'])
    measures = {item['metric']: numeric(item['value']) for item in row['measures']
                if item['metric'] in available and item.get('value') is not None}
    return {'path': path, 'measures': measures}


def sanitized_gate(data: dict):
    status = data['projectStatus']
    conditions = []
    for condition in status['conditions']:
        row = {key: identifier(condition[key]) for key in ('metricKey', 'status', 'comparator')}
        row['errorThreshold'] = numeric(condition['errorThreshold'])
        if condition.get('actualValue') is not None:
            row['actualValue'] = numeric(condition['actualValue'])
        conditions.append(row)
    return {'status': identifier(status['status']), 'conditions': conditions,
            'ignoredConditions': bool(status.get('ignoredConditions'))}


def meets_policy(metric, comparator, threshold):
    operator, limit = REQUIRED_CONDITIONS[metric]
    return comparator == operator and ((operator == 'GT' and float(threshold) <= limit)
                                       or (operator == 'LT' and float(threshold) >= limit))


def assess_gate(gate: dict, scanner_exit: int):
    weaker = sorted(condition['metricKey'] for condition in gate['conditions']
                    if condition['metricKey'] in REQUIRED and not meets_policy(
                        condition['metricKey'], condition['comparator'], condition['errorThreshold']))
    evaluated = {condition['metricKey'] for condition in gate['conditions']
                 if condition.get('status') in ('OK', 'ERROR') and 'actualValue' in condition}
    missing = sorted(REQUIRED - evaluated)
    failed = sorted(condition['metricKey'] for condition in gate['conditions'] if condition['status'] == 'ERROR')
    passed = (scanner_exit == 0 and gate['status'] == 'OK' and not gate['ignoredConditions']
              and not missing and not failed and not weaker)
    return {'passed': passed, 'scannerExit': scanner_exit, 'failedConditions': failed,
            'unassessedConditions': missing, 'weakerConditions': weaker,
            'note': 'Fresh evaluation has no earlier project snapshot; missing new-code evidence is not a pass.' if missing else ''}


def paginated(path, field, token, **parameters):
    result = []
    for page in range(1, 101):
        data = api(path, token=token, ps=100, p=page, **parameters)
        batch = data[field]
        total = data.get('paging', {}).get('total', data.get('total'))
        if not isinstance(total, int) or total < 0:
            raise RuntimeError('Missing findings total')
        result.extend(batch)
        if len(result) == total:
            return result
        if not batch or len(result) > total:
            raise RuntimeError('Incomplete or inconsistent findings pagination')
    raise RuntimeError('Report exceeded the evaluation pagination safety bound')


SCAN_STAGES = frozenset({'frontend-install', 'frontend-coverage', 'lcov-normalization', 'utility-coverage',
                         'scanner-begin', 'backend-coverage', 'opencover-validation',
                         'scanner-end', 'completed'})
# Export only fixed labels, counts and compiler codes—not matched lines or raw logs.
LOG_MARKERS = {
    'frontend-tests': r'\bTest Files\s+[0-9]+ passed',
    'frontend-tests-failed': r'\bTest Files\s+[0-9]+ failed|FAIL\s+src/',
    'lcov-analysis': r'Sensor JavaScript/TypeScript Coverage|Analysing .{0,500}lcov\.info',
    'backend-tests-passed': r'Passed!\s*-\s*Failed:\s*0,\s*Passed:\s*[0-9]+',
    'backend-tests-failed': r'Failed!\s*-\s*Failed:\s*[1-9][0-9]*|Test Run Aborted',
    'opencover-analysis': r'Parsing the OpenCover report|Coverage Report Statistics:',
    'scanner-begin-success': r'Pre-processing succeeded',
    'scanner-begin-failed': r'Pre-processing failed',
    'scanner-end-success': r'Post-processing succeeded',
    'scanner-end-failed': r'Post-processing failed',
    'analysis-uploaded': r'Analysis report uploaded|ANALYSIS SUCCESSFUL',
    'scanner-engine-failed': r'scanner engine did not complete successfully|Error during SonarScanner Engine execution',
    'gate-failed': r'QUALITY GATE STATUS: (?:FAILED|ERROR)|Quality Gate failed',
    'authorization-error': r'Not authorized|Unauthorized|HTTP (?:401|403)|status code (?:401|403)',
    'connection-error': r'Connection refused|Connection reset|Read timed out|RemoteDisconnected',
    'jre-provision-error': r'JRE provisioning failed|Failed to get JRE|Unable to download JRE',
    'git-pr-unsupported': r'pull request analysis.*(?:not supported|requires)|sonar\.pullrequest.*(?:not supported|requires)',
    'no-dotnet-project': r'No projectinfo files were found|could not collect the required information about your projects',
    'no-coverage': r'No coverage report can be found|No report imported, no coverage information',
    'npm-error': r'npm (?:error|ERR!)',
    'dependency-restore-error': r'Failed to restore|Unable to load the service index',
}


class EvaluationFailure(RuntimeError):
    def __init__(self, code: str):
        super().__init__(code)
        self.code = code


def scanner_diagnostics(stage_file: Path, log_file: Path, scanner_exit: int,
                        metadata_file: Path) -> dict:
    stage = stage_file.read_text().strip() if stage_file.is_file() else 'not-started'
    if stage not in SCAN_STAGES:
        stage = 'not-started' if stage == 'not-started' else 'unrecognized'
    log = log_file.read_text(errors='replace') if log_file.is_file() else ''
    markers = {label: len(re.findall(pattern, log, re.IGNORECASE)) for label, pattern in LOG_MARKERS.items()}
    compiler_codes = sorted(set(re.findall(r'\berror\s+((?:CS|MSB|NU|NETSDK)[0-9]{3,5})\b', log)))[:50]
    return {'stage': stage, 'scannerExit': scanner_exit,
            'explicitTaskMetadataPresent': metadata_file.is_file(),
            'markers': markers, 'compilerErrorCodes': compiler_codes}


TRX_OUTCOMES = frozenset({'Passed', 'Failed', 'Error', 'Timeout', 'Aborted', 'NotExecuted',
                          'Inconclusive', 'NotRunnable', 'Disconnected'})
TRX_FAILURES = frozenset({'Failed', 'Error', 'Timeout', 'Aborted', 'Inconclusive', 'NotRunnable', 'Disconnected'})
TRX_MARKERS = {
    'assert-equal': r'Assert\.Equal\(\) Failure|Assert\.Equal failed',
    'assert-throws': r'Assert\.Throws\(\) Failure|Assert\.ThrowsAny',
    'assert-true-false': r'Assert\.(?:True|False)\(\) Failure',
    'assert-contains': r'Assert\.(?:Contains|DoesNotContain)\(\) Failure',
    'assert-empty-single': r'Assert\.(?:Empty|Single)\(\) Failure',
    'assert-null': r'Assert\.(?:Null|NotNull)\(\) Failure',
    'test-timeout': r'TaskCanceledException|TimeoutException|OperationCanceledException',
    'io-error': r'System\.IO\.(?:IOException|FileNotFoundException|DirectoryNotFoundException)',
    'unauthorized-access': r'System\.UnauthorizedAccessException',
    'invalid-operation': r'System\.InvalidOperationException',
    'sqlite-error': r'Microsoft\.Data\.Sqlite\.SqliteException|SQLite Error',
    'backup-unsafe-path': r'Backup directories must not traverse symbolic links|Backup directory must be accessible only to the service account',
    'backup-insufficient-space': r'Insufficient free space for a safe backup',
    'test-database-scope': r'Expected an isolated FocusUp test database',
    'database-locked': r'database is locked|database is busy',
    'host-content-root': r'Solution root could not be located|content root path|Could not load file or assembly',
}


def summarize_trx(private_root: Path) -> dict:
    # TRX is only read inside the temporary directory. Report validated method
    # identities, outcome counts and fixed diagnostic categories, never test names
    # with parameter values, raw failure messages, stack traces, or output.
    files = list(private_root.rglob('sonar-backend-tests.trx'))
    if len(files) != 1:
        return {'available': False, 'reason': 'missing' if not files else 'ambiguous'}
    if files[0].stat().st_size > 32 * 1024 * 1024:
        return {'available': False, 'reason': 'oversized'}
    root = ET.parse(files[0]).getroot()
    methods = {}
    for unit in root.findall('.//{*}UnitTest'):
        method = unit.find('{*}TestMethod')
        if method is None:
            continue
        class_name = method.get('className', '').split(',')[0]
        method_name = method.get('name', '')
        if (re.fullmatch(r'FocusUp\.Tests\.[A-Za-z0-9_.+`]+', class_name)
                and re.fullmatch(r'[A-Za-z_][A-Za-z0-9_]*', method_name)):
            methods[unit.get('id')] = class_name + '.' + method_name
    outcomes = {}
    failures = []
    for result in root.findall('.//{*}UnitTestResult'):
        raw_outcome = result.get('outcome', '')
        outcome = raw_outcome if raw_outcome in TRX_OUTCOMES else 'Other'
        outcomes[outcome] = outcomes.get(outcome, 0) + 1
        if outcome not in TRX_FAILURES:
            continue
        message = result.findtext('{*}Output/{*}ErrorInfo/{*}Message', '')
        stack = result.findtext('{*}Output/{*}ErrorInfo/{*}StackTrace', '')
        categories = [label for label, pattern in TRX_MARKERS.items() if re.search(pattern, message + '\n' + stack, re.IGNORECASE)]
        failures.append({'method': methods.get(result.get('testId'), '(method not available)'),
                         'outcome': outcome, 'categories': categories})
    return {'available': True, 'outcomes': outcomes, 'failures': failures}


def read_task_metadata(metadata_file: Path) -> tuple[str, str]:
    # The official scanner property writes to our dedicated private path. Older
    # scanner variants may disregard it, so accept exactly one known default file.
    if metadata_file.is_file():
        report, location = metadata_file, 'explicit'
    else:
        reports = list((ROOT / '.sonarqube').rglob('report-task.txt'))
        if len(reports) != 1:
            raise EvaluationFailure('missing-task-metadata' if not reports else 'ambiguous-task-metadata')
        report, location = reports[0], 'scanner-default'
    text = report.read_text()
    if len(text) > 8192:
        raise EvaluationFailure('invalid-task-metadata')
    values = dict(line.split('=', 1) for line in text.splitlines() if '=' in line)
    task_id = values.get('ceTaskId', '')
    if not re.fullmatch(r'[A-Za-z0-9_-]{1,150}', task_id):
        raise EvaluationFailure('invalid-task-id')
    if values.get('projectKey') != PROJECT or values.get('serverUrl', '').rstrip('/') != HOST:
        raise EvaluationFailure('unexpected-task-project-or-server')
    return task_id, location


def completed_analysis(task_id: str, admin_token: str, revision: str) -> str:
    for _ in range(120):
        ce = api('/api/ce/task', token=admin_token, id=task_id)['task']
        if ce.get('id') != task_id or ce.get('componentKey') != PROJECT:
            raise EvaluationFailure('unexpected-compute-task-scope')
        if ce['status'] == 'SUCCESS':
            break
        if ce['status'] in ('FAILED', 'CANCELED'):
            raise EvaluationFailure('compute-task-' + ce['status'].lower())
        if ce['status'] not in ('PENDING', 'IN_PROGRESS'):
            raise EvaluationFailure('unknown-compute-task-status')
        time.sleep(2)
    else:
        raise EvaluationFailure('compute-task-timeout')
    analysis_id = identifier(ce['analysisId'])
    # Do not claim the checkout revision until the local server confirms the
    # exact completed analysis. There is only one private project/snapshot.
    analyses = api('/api/project_analyses/search', token=admin_token, project=PROJECT, ps=10)['analyses']
    matches = [x for x in analyses if x.get('key') == analysis_id]
    if len(matches) != 1 or matches[0].get('revision') != revision:
        raise EvaluationFailure('analysis-revision-not-confirmed')
    return analysis_id


def export_reports(directory, admin_token, scanner_exit, revision, metadata_file):
    task_id, location = read_task_metadata(metadata_file)
    analysis_id = completed_analysis(task_id, admin_token, revision)
    save(directory, 'analysis.json', {'revision': revision, 'taskStatus': 'SUCCESS',
                                     'analysisId': analysis_id, 'taskMetadataLocation': location})
    gate = sanitized_gate(api('/api/qualitygates/project_status', token=admin_token,
                             analysisId=analysis_id))
    save(directory, 'quality-gate.json', gate)
    assessment = assess_gate(gate, scanner_exit)
    save(directory, 'evaluation-status.json', assessment)
    catalog = api('/api/metrics/search', token=admin_token, ps=500)['metrics']
    available = METRICS & {x['key'] for x in catalog}
    metric_data = api('/api/measures/component', token=admin_token, component=PROJECT,
                      metricKeys=','.join(sorted(available)))
    measures = {}
    for item in metric_data['component']['measures']:
        metric = item['metric']
        if metric in available:
            value = item.get('value', item.get('period', {}).get('value'))
            if value is not None:
                measures[metric] = numeric(value)
    save(directory, 'metrics.json', {'measures': measures, 'unavailableMetrics': sorted(METRICS - measures.keys())})
    # Select a supported parameter from the local server's advertised API schema.
    schema = api('/api/webservices/list', token=admin_token)
    search = next(action for service in schema['webServices'] if service['path'] == 'api/issues'
                  for action in service['actions'] if action['key'] == 'search')
    params = {p['key'] for p in search['params']}
    component_parameter = 'components' if 'components' in params else 'componentKeys'
    if component_parameter not in params:
        raise RuntimeError('Unsupported issues API scope')
    issues = paginated('/api/issues/search', 'issues', admin_token, **{component_parameter: PROJECT})
    save(directory, 'issues.json', {'total': len(issues), 'findings': [sanitize_finding(x) for x in issues]})
    # SonarQube 26.12 removed projectKey from the hotspots search API.
    hotspots = paginated('/api/hotspots/search', 'hotspots', admin_token, project=PROJECT)
    save(directory, 'hotspots.json', {'total': len(hotspots), 'findings': [sanitize_finding(x, True) for x in hotspots]})
    file_metrics = available & FILE_COVERAGE_METRICS
    if file_metrics:
        files = paginated('/api/measures/component_tree', 'components', admin_token, component=PROJECT,
                          metricKeys=','.join(sorted(file_metrics)), qualifiers='FIL', strategy='leaves')
        coverage_rows = [sanitize_coverage_file(row, file_metrics) for row in files]
        save(directory, 'coverage-by-file.json', {'total': len(files), 'files': coverage_rows})
    print(f'SonarQube gate={gate["status"]}, issues={len(issues)}, hotspots={len(hotspots)}, '
          f'failed={assessment["failedConditions"]}, unassessed={assessment["unassessedConditions"]}')
    return assessment['passed']


def main():
    if os.environ.get('RUNNER_ENVIRONMENT') != 'github-hosted' or os.environ.get('SONAR_HOST_URL') != HOST:
        raise RuntimeError('CI evaluation requires a GitHub-hosted runner and the fixed loopback service')
    directory = Path(os.environ['SONAR_REPORT_DIR']).resolve()
    runner_temp = Path(os.environ['RUNNER_TEMP']).resolve()
    if not directory.is_relative_to(runner_temp) or directory == runner_temp:
        raise RuntimeError('Reports must remain within a dedicated runner-temporary directory')
    directory.mkdir(mode=0o700, parents=True, exist_ok=True)
    revision = subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=ROOT, text=True).strip()
    if not re.fullmatch(r'[0-9a-f]{40}', revision):
        raise RuntimeError('Unexpected revision')
    stage = 'server-readiness'
    try:
        expected = os.environ['SONAR_VERSION_EXPECTED']
        wait_ready(expected)
        save(directory, 'environment.json', {'revision': revision, 'sonarVersion': expected,
                                              'scannerVersion': '12.2.0', 'serverScope': 'runner-loopback'})
        stage = 'private-project-bootstrap'
        password = 'Aa9!' + secrets.token_urlsafe(32)
        mask(password)
        api('/api/users/change_password', basic='admin:admin', method='POST', login='admin',
            previousPassword='admin', password=password)
        basic = 'admin:' + password
        api('/api/projects/create', basic=basic, method='POST', name='FocusUp CI evaluation',
            project=PROJECT, visibility='private')
        admin_token = api('/api/user_tokens/generate', basic=basic, method='POST',
                          name='evaluation-admin', type='USER_TOKEN')['token']
        analysis_token = api('/api/user_tokens/generate', basic=basic, method='POST', name='evaluation-analysis',
                             type='PROJECT_ANALYSIS_TOKEN', projectKey=PROJECT)['token']
        mask(admin_token)
        mask(analysis_token)
        # No project source is sent with an administrative token; use it only for setup and report reads.
        # Do not let scanner auto-detect GitHub PR analysis (Community edition
        # evaluates its local main branch), or inherit a workflow credential.
        common = {k: v for k, v in os.environ.items()
                  if not k.startswith(('GITHUB_', 'ACTIONS_')) and k not in {
            'SONAR_TOKEN', 'SONAR_ADMIN_TOKEN', 'GITHUB_TOKEN', 'GH_TOKEN', 'ACTIONS_RUNTIME_TOKEN',
            'ACTIONS_ID_TOKEN_REQUEST_TOKEN', 'NODE_AUTH_TOKEN', 'NPM_TOKEN', 'NUGET_AUTH_TOKEN'}}
        common.update(SONAR_HOST_URL=HOST, SONAR_PROJECT_KEY=PROJECT, SONAR_LOCAL_BRANCH='main')
        stage = 'gate-configuration'
        setup = subprocess.run([sys.executable, str(ROOT / 'Project/security/sonar/configure-local-gate.py')],
                               cwd=ROOT, env={**common, 'SONAR_ADMIN_TOKEN': admin_token},
                               capture_output=True, text=True, check=False)
        if setup.returncode != 0:
            raise RuntimeError('Local gate configuration failed; no gate weakening or scan attempted')
        config = json.loads(setup.stdout)
        configured = {row['metric']: {'operator': identifier(row['op']), 'threshold': numeric(row['error'])}
                      for row in config['qualityGate']['conditions']}
        if not REQUIRED.issubset(configured) or any(not meets_policy(metric, configured[metric]['operator'], configured[metric]['threshold']) for metric in REQUIRED):
            raise RuntimeError('Required local quality gate conditions are missing or weaker than policy')
        if config['newCode'].get('branchKey') != 'main' or config['newCode']['type'] != 'NUMBER_OF_DAYS' or str(config['newCode']['value']) != '30':
            raise RuntimeError('Required local new-code period not confirmed')
        save(directory, 'gate-configuration.json', {'conditions': configured, 'newCode': {'type': 'NUMBER_OF_DAYS', 'days': 30}})
        stage = 'coverage-and-scanner'
        with tempfile.TemporaryDirectory(prefix='focusup-sonar-private-', dir=runner_temp) as private:
            # Raw scanner output and all coverage reports are private to this runner and deleted.
            stage_file = Path(private) / 'stage.txt'
            metadata_file = Path(private) / 'report-task.txt'
            env = {**common, 'SONAR_TOKEN': analysis_token, 'SONAR_PRIVATE_WORK_DIR': private,
                   'SONAR_USER_HOME': str(Path(private) / 'cache'),
                   'SONAR_STAGE_FILE': str(stage_file), 'SONAR_TASK_METADATA': str(metadata_file),
                   'SONAR_USE_HOST_JDK': '1'}
            log = Path(private) / 'scan.log'
            with log.open('w', encoding='utf-8') as output:
                scanner = subprocess.run(['bash', 'Project/security/sonar/scan-local.sh'], cwd=ROOT,
                                         env=env, stdout=output, stderr=subprocess.STDOUT, check=False)
            # A nonzero scanner code can indicate a properly failed quality gate. Export first.
            diagnostics = scanner_diagnostics(stage_file, log, scanner.returncode, metadata_file)
            save(directory, 'scanner-diagnostics.json', diagnostics)
            try:
                backend_tests = summarize_trx(Path(private))
            except (ET.ParseError, OSError, ValueError):
                backend_tests = {'available': False, 'reason': 'invalid'}
            save(directory, 'backend-test-diagnostics.json', backend_tests)
            print(f'Local scanner stage={diagnostics["stage"]}, exit={scanner.returncode}, '
                  f'task-metadata={diagnostics["explicitTaskMetadataPresent"]}')
            if backend_tests.get('available'):
                print(f'Backend test outcomes: {backend_tests["outcomes"]}')
                for failure in backend_tests['failures']:
                    print(f'Failed backend test: {failure["method"]}; categories={failure["categories"]}')
            stage = 'compute-engine-and-report-export'
            passed = export_reports(directory, admin_token, scanner.returncode, revision, metadata_file)
        return 0 if passed else 1
    except Exception as error:
        # Do not print raw exception text from subprocess or API response bodies.
        failure = {'revision': revision, 'passed': False, 'stage': stage,
                   'reason': type(error).__name__}
        if isinstance(error, EvaluationFailure):
            failure['code'] = error.code
        if isinstance(error, SonarHttpError):
            failure['httpStatus'] = error.status
            failure['apiPath'] = error.path
        save(directory, 'incomplete.json', failure)
        code = failure.get('code', failure['reason'])
        print(f'Local Sonar evaluation incomplete at {stage} ({code}); no passing result claimed.', file=sys.stderr)
        return 1


if __name__ == '__main__':
    sys.exit(main())
