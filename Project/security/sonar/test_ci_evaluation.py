from http.client import RemoteDisconnected
from types import SimpleNamespace
import importlib.util
from pathlib import Path
import unittest
import tempfile
import json
from unittest.mock import patch

MODULE = Path(__file__).with_name('run-ci-evaluation.py')
spec = importlib.util.spec_from_file_location('sonar_evaluation', MODULE)
sonar = importlib.util.module_from_spec(spec)
spec.loader.exec_module(sonar)


def condition(metric, status='OK', actual='1'):
    op, threshold = sonar.REQUIRED_CONDITIONS[metric]
    return {'metricKey': metric, 'status': status, 'actualValue': actual,
            'comparator': op, 'errorThreshold': str(threshold)}


class ReadinessTests(unittest.TestCase):
    def test_transient_closed_connection_then_up(self):
        with patch.object(sonar.subprocess, 'run', return_value=SimpleNamespace(returncode=0, stdout='true\n')), \
             patch.object(sonar, 'api', side_effect=[RemoteDisconnected('not listening yet'),
                                                     {'status': 'UP', 'version': 'test'}]) as request, \
             patch.object(sonar.time, 'sleep'):
            self.assertEqual(sonar.wait_ready('test', max_attempts=3)['status'], 'UP')
            self.assertEqual(request.call_count, 2)

    def test_startup_retry_is_bounded(self):
        with patch.object(sonar.subprocess, 'run', return_value=SimpleNamespace(returncode=0, stdout='true\n')), \
             patch.object(sonar, 'api', side_effect=RemoteDisconnected('not ready')) as request, \
             patch.object(sonar.time, 'sleep'):
            with self.assertRaisesRegex(RuntimeError, 'startup deadline'):
                sonar.wait_ready('test', max_attempts=3, interval=0)
            self.assertEqual(request.call_count, 3)

    def test_deadline_stops_even_before_max_attempts(self):
        with patch.object(sonar.time, 'monotonic', side_effect=[0, 0, 0, 5, 5]), \
             patch.object(sonar.subprocess, 'run', return_value=SimpleNamespace(returncode=0, stdout='true')), \
             patch.object(sonar, 'api', side_effect=RemoteDisconnected('not ready')) as request:
            with self.assertRaisesRegex(RuntimeError, 'startup deadline'):
                sonar.wait_ready('test', timeout_seconds=3, max_attempts=180)
            self.assertEqual(request.call_count, 1)

    def test_service_unavailable_then_up(self):
        with patch.object(sonar.subprocess, 'run', return_value=SimpleNamespace(returncode=0, stdout='true')), \
             patch.object(sonar, 'api', side_effect=[sonar.SonarHttpError('/api/system/status', 503),
                                                     {'status': 'UP', 'version': 'test'}]) as request, \
             patch.object(sonar.time, 'sleep'):
            self.assertEqual(sonar.wait_ready('test', max_attempts=3)['status'], 'UP')
            self.assertEqual(request.call_count, 2)

    def test_auth_schema_and_wrong_version_fail_without_retry(self):
        for invalid in [sonar.SonarHttpError('/api/system/status', 401), {'status': 'not valid'},
                        {'status': 'UP', 'version': 'wrong'}]:
            with self.subTest(invalid=invalid), \
                 patch.object(sonar.subprocess, 'run', return_value=SimpleNamespace(returncode=0, stdout='true')), \
                 patch.object(sonar, 'api', side_effect=[invalid]) as request:
                with self.assertRaises(RuntimeError):
                    sonar.wait_ready('test', max_attempts=3)
                self.assertEqual(request.call_count, 1)

    def test_stopped_container_fails_before_request(self):
        with patch.object(sonar.subprocess, 'run', return_value=SimpleNamespace(returncode=0, stdout='false')), \
             patch.object(sonar, 'api') as request:
            with self.assertRaisesRegex(RuntimeError, 'exited during startup'):
                sonar.wait_ready('test', max_attempts=3)
            request.assert_not_called()


class ScannerEvidenceTests(unittest.TestCase):
    def test_allowlist_diagnostics_omit_sensitive_log_and_stage(self):
        with tempfile.TemporaryDirectory() as temporary:
            directory = Path(temporary)
            stage = directory / 'stage'
            log = directory / 'scan.log'
            metadata = directory / 'report-task.txt'
            stage.write_text('backend-coverage')
            log.write_text('Pre-processing succeeded.\nerror CS1234: private credential abcFakeSecret\n'
                           'Failed! - Failed: 1, Passed: 200\n')
            output = sonar.scanner_diagnostics(stage, log, 1, metadata)
            self.assertEqual(output['stage'], 'backend-coverage')
            self.assertEqual(output['scannerExit'], 1)
            self.assertEqual(output['markers']['scanner-begin-success'], 1)
            self.assertEqual(output['markers']['backend-tests-failed'], 1)
            self.assertEqual(output['compilerErrorCodes'], ['CS1234'])
            self.assertFalse(output['explicitTaskMetadataPresent'])
            self.assertNotIn('abcFakeSecret', json.dumps(output))
            stage.write_text('abcFakeSecret')
            self.assertEqual(sonar.scanner_diagnostics(stage, log, 1, metadata)['stage'], 'unrecognized')

    def test_trx_sanitizes_test_parameters_failure_messages_stack_and_output(self):
        with tempfile.TemporaryDirectory() as temporary:
            directory = Path(temporary)
            trx = directory / 'sonar-backend-tests.trx'
            trx.write_text("""<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
              <TestDefinitions><UnitTest id="test-1" name="Checks(secret=private-token-123)">
                <TestMethod className="FocusUp.Tests.BackupTests, FocusUp.Tests" name="Checks" />
              </UnitTest></TestDefinitions><Results>
                <UnitTestResult testId="test-1" testName="Checks(secret=private-token-123)" outcome="Failed">
                  <Output><ErrorInfo><Message>Assert.Throws() Failure: private-token-123</Message>
                  <StackTrace>System.InvalidOperationException: private-token-123</StackTrace></ErrorInfo>
                  <StdOut>private-token-123</StdOut></Output></UnitTestResult>
              </Results></TestRun>""")
            result = sonar.summarize_trx(directory)
            self.assertEqual(result['outcomes'], {'Failed': 1})
            self.assertEqual(result['failures'], [{'method': 'FocusUp.Tests.BackupTests.Checks',
                                                  'outcome': 'Failed', 'categories': ['assert-throws', 'invalid-operation']}])
            self.assertNotIn('private-token-123', json.dumps(result))

    def test_explicit_metadata_bound_to_local_project_host_and_task(self):
        with tempfile.TemporaryDirectory() as temporary:
            file = Path(temporary) / 'report-task.txt'
            file.write_text(f'projectKey={sonar.PROJECT}\nserverUrl={sonar.HOST}\nceTaskId=local-task-123\n')
            self.assertEqual(sonar.read_task_metadata(file), ('local-task-123', 'explicit'))
            file.write_text(f'projectKey=foreign\nserverUrl={sonar.HOST}\nceTaskId=local-task-123\n')
            with self.assertRaisesRegex(sonar.EvaluationFailure, 'unexpected-task-project-or-server'):
                sonar.read_task_metadata(file)
            file.write_text(f'projectKey={sonar.PROJECT}\nserverUrl=https://external.invalid\nceTaskId=local-task-123\n')
            with self.assertRaises(sonar.EvaluationFailure):
                sonar.read_task_metadata(file)

    def test_missing_task_metadata_is_explicit_failure(self):
        with tempfile.TemporaryDirectory() as temporary, patch.object(sonar, 'ROOT', Path(temporary)):
            with self.assertRaisesRegex(sonar.EvaluationFailure, 'missing-task-metadata'):
                sonar.read_task_metadata(Path(temporary) / 'report-task.txt')

    def test_compute_engine_completed_revision_must_match(self):
        revision = 'a' * 40
        ce = {'task': {'id': 'local-task-123', 'componentKey': sonar.PROJECT,
                       'status': 'SUCCESS', 'analysisId': 'analysis-test'}}
        with patch.object(sonar, 'api', side_effect=[ce, {'analyses': [{'key': 'analysis-test', 'revision': revision}]}]):
            self.assertEqual(sonar.completed_analysis('local-task-123', 'dummy', revision), 'analysis-test')
        with patch.object(sonar, 'api', side_effect=[ce, {'analyses': [{'key': 'analysis-test', 'revision': 'b' * 40}]}]):
            with self.assertRaisesRegex(sonar.EvaluationFailure, 'analysis-revision-not-confirmed'):
                sonar.completed_analysis('local-task-123', 'dummy', revision)
        ce['task']['status'] = 'FAILED'
        with patch.object(sonar, 'api', return_value=ce):
            with self.assertRaisesRegex(sonar.EvaluationFailure, 'compute-task-failed'):
                sonar.completed_analysis('local-task-123', 'dummy', revision)


class EvaluationPolicyTests(unittest.TestCase):
    def test_all_evaluated_pass(self):
        gate = {'status': 'OK', 'ignoredConditions': False,
                'conditions': [condition(metric) for metric in sonar.REQUIRED]}
        self.assertTrue(sonar.assess_gate(gate, 0)['passed'])

    def test_initial_gate_green_with_missing_new_code_is_not_pass(self):
        gate = {'status': 'OK', 'ignoredConditions': False,
                'conditions': [condition(metric) for metric in sonar.REQUIRED if not metric.startswith('new_')]}
        result = sonar.assess_gate(gate, 0)
        self.assertFalse(result['passed'])
        self.assertIn('new_coverage', result['unassessedConditions'])

    def test_failed_quality_gate_ignored_condition_or_scanner_fails(self):
        gate = {'status': 'ERROR', 'ignoredConditions': False,
                'conditions': [condition(metric, 'ERROR' if metric == 'new_coverage' else 'OK')
                               for metric in sonar.REQUIRED]}
        result = sonar.assess_gate(gate, 1)
        self.assertFalse(result['passed'])
        self.assertEqual(result['failedConditions'], ['new_coverage'])
        valid = {'status': 'OK', 'ignoredConditions': True,
                 'conditions': [condition(metric) for metric in sonar.REQUIRED]}
        self.assertFalse(sonar.assess_gate(valid, 0)['passed'])
        valid['ignoredConditions'] = False
        self.assertFalse(sonar.assess_gate(valid, 1)['passed'])

    def test_green_gate_with_weaker_threshold_is_not_pass(self):
        conditions = [condition(metric) for metric in sonar.REQUIRED]
        next(row for row in conditions if row['metricKey'] == 'new_coverage')['errorThreshold'] = '80'
        gate = {'status': 'OK', 'ignoredConditions': False, 'conditions': conditions}
        result = sonar.assess_gate(gate, 0)
        self.assertFalse(result['passed'])
        self.assertEqual(result['weakerConditions'], ['new_coverage'])

    def test_findings_never_export_raw_message_flows_or_identifying_details(self):
        row = {'component': sonar.PROJECT + ':Project/Backend/FocusUp/Program.cs',
               'rule': 'csharpsquid:S2077', 'line': 40, 'status': 'OPEN', 'type': 'BUG',
               'message': 'potential secret value', 'author': 'private@example.invalid',
               'flows': [{'message': 'source contents'}], 'key': 'local-random-key',
               'impacts': [{'softwareQuality': 'SECURITY', 'severity': 'HIGH'}]}
        output = sonar.sanitize_finding(row)
        self.assertEqual(output, {'path': 'Project/Backend/FocusUp/Program.cs', 'line': 40,
                                  'rule': 'csharpsquid:S2077', 'status': 'OPEN', 'type': 'BUG',
                                  'impacts': [{'quality': 'SECURITY', 'severity': 'HIGH'}]})

    def test_hotspot_sanitizer_keeps_status_not_message(self):
        output = sonar.sanitize_finding({'component': sonar.PROJECT + ':src/Auth.vue',
                                         'ruleKey': 'typescript:S2068', 'line': 5,
                                         'status': 'TO_REVIEW', 'vulnerabilityProbability': 'HIGH',
                                         'message': 'do not export literal'}, True)
        self.assertEqual(output['probability'], 'HIGH')
        self.assertNotIn('message', output)

    def test_reject_other_project_traversal_or_non_numeric_data(self):
        for value in ('not-our-project:src/safe.ts', sonar.PROJECT + ':../secret', sonar.PROJECT + ':/private'):
            with self.subTest(value=value), self.assertRaises(ValueError):
                sonar.component_path(value)
        with self.assertRaises(ValueError):
            sonar.numeric('some-token')

    def test_paginate_complete_only(self):
        with patch.object(sonar, 'api', side_effect=[{'issues': [1], 'paging': {'total': 2}},
                                                     {'issues': [2], 'paging': {'total': 2}}]):
            self.assertEqual(sonar.paginated('/api/issues/search', 'issues', 'dummy'), [1, 2])
        with patch.object(sonar, 'api', return_value={'issues': [], 'paging': {'total': 2}}):
            with self.assertRaises(RuntimeError):
                sonar.paginated('/api/issues/search', 'issues', 'dummy')

    def test_gate_export_omits_untrusted_payload(self):
        gate = {'projectStatus': {'status': 'OK', 'ignoredConditions': False,
                                  'conditions': [condition('new_coverage')],
                                  'periods': [{'metadata': 'secret'}], 'extra': 'secret'}}
        output = sonar.sanitized_gate(gate)
        self.assertNotIn('periods', output)
        self.assertNotIn('extra', output)


class FileCoverageEvidenceTests(unittest.TestCase):
    def test_only_scoped_paths_and_numeric_allowed_metrics_are_returned(self):
        row = {'key': sonar.PROJECT + ':Project/src/example.ts', 'name': 'private-string',
               'measures': [{'metric': 'line_coverage', 'value': '82.5'},
                            {'metric': 'uncovered_lines', 'value': '3'},
                            {'metric': 'private-string', 'value': 'secret'}]}
        result = sonar.sanitize_coverage_file(row, sonar.FILE_COVERAGE_METRICS)
        self.assertEqual(result, {'path': 'Project/src/example.ts',
                                  'measures': {'line_coverage': '82.5', 'uncovered_lines': '3'}})
        self.assertNotIn('private-string', json.dumps(result))

    def test_untrusted_path_and_nonnumeric_metric_fail_closed(self):
        for row in ({'key': 'another-project:Project/source.cs', 'measures': []},
                    {'key': sonar.PROJECT + ':Project/../../secret', 'measures': []},
                    {'key': sonar.PROJECT + ':Project/source.cs',
                     'measures': [{'metric': 'coverage', 'value': 'not-a-number'}]}):
            with self.subTest(row=row), self.assertRaises(ValueError):
                sonar.sanitize_coverage_file(row, sonar.FILE_COVERAGE_METRICS)


if __name__ == '__main__':
    unittest.main()
