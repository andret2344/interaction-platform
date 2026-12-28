#!/usr/bin/env python3
"""Build a Linux service bundle from committed inputs, without machine configuration."""
import hashlib
from pathlib import Path
import subprocess as sp
import tarfile
import tempfile

root = Path(__file__).resolve().parents[1]
inputs = [
    'backend/bin', 'backend/composer.json', 'backend/composer.lock', 'backend/migrations',
    'backend/public', 'backend/src', 'contracts', 'infra/debian', 'web/index.html',
    'web/package.json', 'web/package-lock.json', 'web/public', 'web/scripts', 'web/src',
    'web/tsconfig.json', 'web/vite.config.ts',
]


def git(*args):
    return sp.check_output(['git', *args], cwd=root, text=True).strip()


if git('status', '--porcelain', '--', *inputs):
    raise SystemExit('Commit or set aside changes to service inputs before packaging HEAD.')
revision = git('rev-parse', 'HEAD')
stamp = git('show', '-s', '--format=%ct', revision)
name = f'Yours-Remotely-service-{revision[:12]}.tar.gz'
output = root / 'artifacts'
output.mkdir(exist_ok=True)
with tempfile.TemporaryDirectory(prefix='yr-service-') as name_tmp:
    tmp = Path(name_tmp)
    source = tmp / 'source.tar'
    sp.run(['git', 'archive', '--output', source, revision, '--', *inputs], cwd=root, check=True)
    sp.run(['tar', '-xf', source], cwd=tmp, check=True)
    (tmp / 'REVISION').write_text(revision + '\n', encoding='ascii')
    sp.run(['composer', 'install', '--no-dev', '--prefer-dist', '--no-interaction', '--no-plugins',
            '--no-scripts', '--optimize-autoloader'], cwd=tmp/'backend', check=True)
    sp.run(['composer', 'check-platform-reqs', '--no-dev'], cwd=tmp/'backend', check=True)
    sp.run(['npm', 'ci', '--no-audit', '--no-fund'], cwd=tmp/'web', check=True)
    sp.run(['npm', 'run', 'build'], cwd=tmp/'web', check=True)
    archive = tmp / name
    paths = ['REVISION', 'backend', 'contracts', 'infra/debian', 'web/dist']
    sp.run(['tar', '--sort=name', f'--mtime=@{stamp}', '--owner=0', '--group=0', '--numeric-owner',
            '--mode=u=rwX,go=rX', '-czf', archive, *paths], cwd=tmp, check=True)
    with tarfile.open(archive, 'r:gz') as package:
        members = package.getmembers()
        present = {entry.name for entry in members}
        for entry in members:
            path = Path(entry.name)
            if (not (entry.isfile() or entry.isdir()) or path.is_absolute() or '..' in path.parts
                    or path.name in ('.env', 'auth.json', 'service.env') or path.suffix in ('.log', '.key', '.pfx')
                    or {'node_modules', '.git', '.runtime'}.intersection(path.parts)):
                raise SystemExit(f'Forbidden service archive entry: {entry.name}')
        for file in ['backend/vendor/autoload.php', 'backend/bin/migrate.php', 'backend/bin/realtime.php',
                     'backend/bin/prune.php', 'backend/bin/reports.php', 'backend/bin/quarantine-restore.php', 'backend/bin/mail.php',
                     'contracts/activity-events.v1.json', 'contracts/service-origin.txt',
                     'backend/public/index.php', 'contracts/catalog.v1.json', 'web/dist/index.html',
                     'web/dist/sw.js', 'web/dist/third-party-notices.txt',
                     'infra/debian/yours-remotely.nginx', 'infra/debian/php-fpm.conf',
                     'infra/debian/php-worker.inc', 'infra/debian/yours-remotely-mail.service', 'REVISION']:
            if file not in present:
                raise SystemExit(f'Missing {file} in service archive')
    with archive.open('rb') as stream:
        digest = hashlib.file_digest(stream, 'sha256').hexdigest()
    (output / name).write_bytes(archive.read_bytes())
    (output / (name + '.sha256')).write_text(f'{digest}  {name}\n', encoding='ascii')
    print(f'Verified {len(members)} entries. Wrote artifacts/{name} and SHA-256.')
