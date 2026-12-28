import json
import tempfile
import unittest
from pathlib import Path
from check_version import verify


class VersionContractTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.project = Path(self.tmp.name)
        self.frontend = self.project / 'Frontend' / 'focusUp'
        self.backend = self.project / 'Backend' / 'FocusUp'
        self.frontend.mkdir(parents=True)
        self.backend.mkdir(parents=True)

    def tearDown(self):
        self.tmp.cleanup()

    def write(self, frontend, backend=None, locked=None, root_locked=None):
        backend = frontend if backend is None else backend
        locked = frontend if locked is None else locked
        root_locked = frontend if root_locked is None else root_locked
        (self.frontend / 'package.json').write_text(json.dumps({'version': frontend}))
        (self.frontend / 'package-lock.json').write_text(json.dumps({
            'version': locked, 'packages': {'': {'version': root_locked}},
        }))
        (self.backend / 'FocusUp.csproj').write_text(
            f'<Project><PropertyGroup><Version>{backend}</Version></PropertyGroup></Project>'
        )

    def test_valid_versions_and_tags(self):
        for version in ['0.1.0', '1.0.0-rc.1', '2.1.0-beta.2+build.7', '1.0.0-01alpha']:
            with self.subTest(version=version):
                self.write(version)
                self.assertEqual(verify(self.project, f'v{version}'), version)

    def test_invalid_semver(self):
        for version in ['01.0.0', '1.0', 'v1.0.0', '1.0.0-01', '1.0.0-', '1.0.0+']:
            with self.subTest(version=version), self.assertRaises(ValueError):
                self.write(version)
                verify(self.project)

    def test_mismatched_backend(self):
        self.write('0.1.0', backend='0.2.0')
        with self.assertRaises(ValueError):
            verify(self.project)

    def test_mismatched_lock_versions(self):
        for kwargs in [{'locked': '0.2.0'}, {'root_locked': '0.2.0'}]:
            with self.subTest(kwargs=kwargs), self.assertRaises(ValueError):
                self.write('0.1.0', **kwargs)
                verify(self.project)

    def test_mismatched_tag(self):
        self.write('0.1.0')
        with self.assertRaises(ValueError):
            verify(self.project, 'v1.0.0')


if __name__ == '__main__':
    unittest.main()
