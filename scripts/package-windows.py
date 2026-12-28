#!/usr/bin/env python3
"""Build a self-contained, unsigned Windows x64 development ZIP and optional per-user setup."""
from pathlib import Path
import argparse
import hashlib
import json
import os
import re
import shutil
import struct
import subprocess
import tempfile
import time
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[1]
DESKTOP = ROOT / 'desktop'
PROJECT = DESKTOP / 'YoursRemotely.Desktop'
PACKAGING = ROOT / 'packaging/windows'
OUTPUT = ROOT / 'artifacts'
APP = 'YoursRemotely.Desktop'


def require(valid, reason):
    if not valid:
        raise SystemExit(reason)


def verify(stage, version):
    """Check release structure and PE headers without executing a Windows binary on the build host."""
    required = [
        f'{APP}.exe', f'{APP}.dll', f'{APP}.deps.json', f'{APP}.runtimeconfig.json',
        'YoursRemotely.Core.dll', 'Avalonia.Win32.dll', 'System.Windows.Forms.dll',
        'System.Security.Cryptography.ProtectedData.dll', 'coreclr.dll', 'hostfxr.dll', 'hostpolicy.dll',
        'libHarfBuzzSharp.dll', 'libSkiaSharp.dll', 'av_libglesv2.dll',
    ]
    for name in required:
        require((stage / name).is_file() and (stage / name).stat().st_size > 0, f'Missing {name}')
    for file in stage.rglob('*'):
        require(not file.is_symlink(), 'Links are not allowed in a package')
        if file.is_file():
            require(file.suffix.lower() in {'.dll', '.exe'} or file.name in required, f'Unexpected file {file.name}')
    image = (stage / f'{APP}.exe').read_bytes()
    pe = struct.unpack_from('<I', image, 60)[0]
    require(image[:2] == b'MZ' and image[pe:pe+4] == b'PE\0\0', 'Invalid PE image')
    require(struct.unpack_from('<H', image, pe+4)[0] == 0x8664, 'Expected x64 machine')
    require(struct.unpack_from('<H', image, pe+24)[0] == 0x20b, 'Expected PE32+')
    require(struct.unpack_from('<H', image, pe+24+68)[0] == 2, 'Expected a Windows GUI application')
    options = json.loads((stage / f'{APP}.runtimeconfig.json').read_text(encoding='utf-8'))['runtimeOptions']
    frameworks = {f['name']: f['version'] for f in options['includedFrameworks']}
    for framework in ('Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App'):
        require(frameworks.get(framework, '').startswith('10.0.'), f'Missing {framework} runtime')
    manifest = json.loads((stage / f'{APP}.deps.json').read_text(encoding='utf-8'))
    require(manifest['runtimeTarget']['name'].endswith('/win-x64'), 'Unexpected runtime target')
    require(f'{APP}/{version}' in manifest['libraries'], 'Published version does not match the project version')
    print('Verified Windows GUI executable and runtime', frameworks['Microsoft.WindowsDesktop.App'])
    return manifest['libraries']


def notices(libraries):
    """Carry the actual restored component notices, independently of any future project license."""
    obj = json.loads((PROJECT / 'obj/project.assets.json').read_text(encoding='utf-8-sig'))
    packages = [Path(p) for p in obj['packageFolders']]
    output = ['Third-party components bundled with Yours Remotely',
              'These notices apply to their respective components only.', '']
    texts = {}
    for key, metadata in sorted(libraries.items()):
        # Local project references have no NuGet folder. Keep checking every external
        # package and runtime pack, even if a package shares the product's prefix.
        if metadata['type'] == 'project':
            continue
        coords = key.removeprefix('runtimepack.').lower()
        folder = next((p / coords for p in packages if (p / coords).is_dir()), None)
        require(folder, f'Missing restored metadata for {key}')
        spec = ET.parse(next(folder.glob('*.nuspec')))
        license_name = spec.findtext('.//{*}license')
        copyright_text = spec.findtext('.//{*}copyright') or spec.findtext('.//{*}authors')
        output.append(f'{key} | {license_name} | {copyright_text}')
        for file in sorted(folder.iterdir()):
            if file.name.lower() not in ('license.txt', 'license', 'third-party-notices.txt'):
                continue
            body = file.read_text(encoding='utf-8-sig', errors='strict')
            texts.setdefault(body, []).append(f'{key} / {file.name}')
    require(any('The MIT License' in body for body in texts), 'Missing MIT terms')
    texts[(PACKAGING / 'Inter-OFL.txt').read_text(encoding='utf-8')] = ['Inter font / SIL Open Font License']
    for body, origins in texts.items():
        output.extend(['', '=' * 76, *origins, '', body])
    return '\n'.join(output)


def checksum(file):
    digest = hashlib.sha256()
    with file.open('rb') as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b''):
            digest.update(chunk)
    file.with_suffix(file.suffix + '.sha256').write_text(f'{digest.hexdigest()}  {file.name}\n', encoding='ascii')
    print(f'{file.name} ({file.stat().st_size:,} bytes)  SHA-256 {digest.hexdigest()}')


def source_time():
    """Use UTC source time instead of the host time zone and timestamps in a local NuGet cache."""
    stamp = os.getenv('SOURCE_DATE_EPOCH')
    if stamp is None:
        if (ROOT / '.git').exists() and shutil.which('git'):
            stamp = subprocess.check_output(['git', 'show', '-s', '--format=%ct', 'HEAD'], cwd=ROOT, text=True).strip()
        else:
            # git archive sets the tracked files' timestamps to the commit time.
            stamp = str(int((PACKAGING / 'setup.iss').stat().st_mtime))
    require(stamp.isascii() and stamp.isdigit() and len(stamp) <= 10
            and 315532800 <= int(stamp) < 4354819200, 'Invalid SOURCE_DATE_EPOCH for a ZIP archive')
    return int(stamp)


def portable(stage, archive):
    stamp = source_time()
    files = sorted((p for p in stage.rglob('*') if p.is_file()), key=lambda p: p.relative_to(stage).as_posix())
    with zipfile.ZipFile(archive, 'w') as package_file:
        for file in files:
            # Inno Setup reads this private staging copy too. Never touch the build output or cache.
            os.utime(file, (stamp, stamp))
            entry = zipfile.ZipInfo(file.relative_to(stage).as_posix(), time.gmtime(stamp)[:6])
            entry.create_system = 0
            entry.external_attr = 0x20  # Windows archive bit, independent of the builder's umask.
            package_file.writestr(entry, file.read_bytes(), compress_type=zipfile.ZIP_DEFLATED, compresslevel=7)
    with zipfile.ZipFile(archive) as check:
        require(check.testzip() is None, 'Corrupt ZIP entry')
        require(len(check.namelist()) == len(set(n.casefold() for n in check.namelist())), 'Duplicate Windows paths')


def package(compiler=None):
    version = ET.parse(PROJECT / f'{APP}.csproj').findtext('.//Version')
    require(version and re.fullmatch(r'\d+\.\d+\.\d+', version), 'Expected a three-part development build version')
    base = f'Yours-Remotely-{version}-win-x64-unsigned'
    OUTPUT.mkdir(exist_ok=True)
    env = {**os.environ, 'DOTNET_GENERATE_ASPNET_CERTIFICATE': 'false', 'DOTNET_CLI_TELEMETRY_OPTOUT': '1'}
    subprocess.run(['dotnet', 'restore', 'YoursRemotely.slnx', '--locked-mode'], cwd=DESKTOP, check=True, env=env)
    with tempfile.TemporaryDirectory(prefix='package-', dir=OUTPUT) as temp:
        work = Path(temp)
        published = work / 'publish'
        stage = work / 'windows'
        subprocess.run(['dotnet', 'publish', str(PROJECT), '-f', 'net10.0-windows', '-c', 'Release',
                        '--no-restore', '-r', 'win-x64', '--self-contained', 'true',
                        '-p:YoursRemotelyReview=true', '-p:DebugType=None', '-p:DebugSymbols=false', '-o', str(published)],
                       cwd=DESKTOP, check=True, env=env)
        shutil.copytree(published, stage, ignore=shutil.ignore_patterns('*.pdb'))
        libraries = verify(stage, version)
        shutil.copyfile(PACKAGING / 'START-HERE.txt', stage / 'START-HERE.txt')
        (stage / 'THIRD-PARTY-NOTICES.txt').write_text(notices(libraries), encoding='utf-8')
        archive = work / f'{base}.zip'
        portable(stage, archive)
        outputs = [archive]
        if compiler:
            subprocess.run([compiler, '/Qp', f'/DStage={stage}', f'/DBuildVersion={version}',
                            f'/DOutput={work}', f'/DBaseName={base}', str(PACKAGING / 'setup.iss')], check=True)
            outputs.append(work / f'{base}-setup.exe')
        for file in outputs:
            target = OUTPUT / file.name
            file.replace(target)
            checksum(target)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--installer', action='store_true', help='Also compile a Windows installer using Inno Setup 6')
    args = parser.parse_args()
    iscc = None
    if args.installer:
        require(os.name == 'nt', 'The installer requires Windows and Inno Setup 6.')
        fallback = Path(os.environ.get('ProgramFiles(x86)', '')) / 'Inno Setup 6/ISCC.exe'
        iscc = shutil.which('ISCC.exe') or (str(fallback) if fallback.is_file() else None)
        require(iscc, 'Install Inno Setup 6 and ensure ISCC.exe is on the path.')
    package(iscc)
