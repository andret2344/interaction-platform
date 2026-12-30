"""Exercise the actual release steps on Linux without publishing or building an installer."""
import hashlib
from pathlib import Path
import subprocess
import tempfile
import unittest
import xml.etree.ElementTree as ET

import yaml


root = Path(__file__).resolve().parents[1]
workflows = root / '.github/workflows'
plan = yaml.load((workflows / 'windows-package.yml').read_text(), Loader=yaml.BaseLoader)
jobs = plan['jobs']
version_step = next(step['run'] for step in jobs['test-service']['steps'] if step.get('id') == 'version')
create_step = jobs['draft']['steps'][-1]['run']
version = ET.parse(root / 'desktop/YoursRemotely.Desktop/YoursRemotely.Desktop.csproj').findtext('.//Version')
base = f'Yours-Remotely-{version}-win-x64-unsigned'
tag = f'v{version}'


class WindowsRelease(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.work = Path(folder.name)
        # No inherited credentials, checkout or network client in the draft step.
        self.env = {
            'HOME': folder.name, 'PATH': folder.name, 'RUNNER_TEMP': folder.name,
            'GITHUB_OUTPUT': str(self.work / 'outputs'), 'GITHUB_REPOSITORY': 'local/review',
            'GITHUB_SHA': '1' * 40, 'GITHUB_REF_TYPE': 'tag', 'GITHUB_REF_NAME': tag,
            'TAG': tag, 'VERSION': version,
        }
        for tool in ('python3', 'grep', 'tr', 'sha256sum'):
            (self.work / tool).symlink_to('/usr/bin/' + tool)
        gh = self.work / 'gh'
        gh.write_text("""#!/bin/bash
set -eu
case "$*" in
  'api --paginate repos/local/review/releases?'*) echo "${RELEASE:-}" ;;
  'api repos/local/review/git/matching-refs/tags/'*) echo "${REF:-}" ;;
  "api repos/local/review/commits/refs/tags/$TAG --jq .sha") echo "${REVISION:-$GITHUB_SHA}" ;;
  "release create $TAG "*) printf '%s\\n' "$@" > arguments ;;
  *) exit 2 ;;
esac
""")
        gh.chmod(0o700)
        self.assets = [base + '-setup.exe', base + '.zip']
        for name in self.assets:
            path = self.work / name
            path.write_bytes(b'local sample')
            digest = hashlib.sha256(path.read_bytes()).hexdigest()
            (self.work / (name + '.sha256')).write_bytes(f'{digest}  {name}\r\n'.encode())

    def shell(self, step, success=True, **env):
        result = subprocess.run(['/bin/bash', '-eo', 'pipefail', '-c', step], env={**self.env, **env},
                                cwd=root if step == version_step else self.work, capture_output=True, text=True)
        self.assertEqual(result.returncode == 0, success, result.stdout + result.stderr)
        if not success:
            self.assertFalse((self.work / 'arguments').exists())

    def test_only_manual_and_versioned_builds(self):
        self.assertEqual(set(plan['on']), {'workflow_dispatch', 'push'})
        self.assertEqual(set(plan['on']['push']), {'tags'})
        self.assertEqual(plan['permissions'], {'contents': 'read'})
        self.assertEqual([name for name, job in jobs.items() if 'permissions' in job], ['draft'])
        self.assertEqual(jobs['draft']['if'], "github.event_name == 'push' || inputs.draft")
        self.assertTrue({'checks', 'package'} <= set(jobs['draft']['needs']))
        self.assertEqual(jobs['checks']['uses'], './.github/workflows/ci.yml')

    def test_version_gate(self):
        for name in (tag, tag + '-rc.2'):
            self.shell(version_step, GITHUB_REF_NAME=name)
            self.assertIn(f'tag={name}', (self.work / 'outputs').read_text().splitlines())
        for name in (tag + '0', tag + '-rc.0', 'latest', tag.replace('.', 'x') + '-rc.2'):
            self.shell(version_step, False, GITHUB_REF_NAME=name)

    def test_pushed_candidate_is_only_a_draft(self):
        candidate = tag + '-rc.2'
        self.shell(create_step, TAG=candidate, REF='refs/tags/' + candidate)
        args = (self.work / 'arguments').read_text().splitlines()
        self.assertEqual(args[:3], ['release', 'create', candidate])
        self.assertTrue({'--verify-tag', '--draft', '--prerelease', '--latest=false'} <= set(args))
        self.assertEqual(args[-4:], self.assets + [name + '.sha256' for name in self.assets])

    def test_manual_build_targets_the_checked_commit(self):
        self.shell(version_step, GITHUB_REF_TYPE='branch', GITHUB_REF_NAME='develop/example')
        self.assertIn(f'tag={tag}', (self.work / 'outputs').read_text().splitlines())
        self.shell(create_step, GITHUB_REF_TYPE='branch')
        args = (self.work / 'arguments').read_text().splitlines()
        self.assertIn('--draft', args)
        self.assertEqual(args[args.index('--target') + 1], self.env['GITHUB_SHA'])
        self.assertNotIn('--verify-tag', args)

    def test_invalid_or_existing_assets_cannot_be_published(self):
        self.shell(create_step, False, RELEASE=tag)
        self.shell(create_step, False, REVISION='2' * 40)
        self.shell(create_step, False, GITHUB_REF_TYPE='branch', REF='refs/tags/' + tag, REVISION='2' * 40)
        (self.work / self.assets[0]).write_bytes(b'changed')
        self.shell(create_step, False)


if __name__ == '__main__':
    unittest.main()
