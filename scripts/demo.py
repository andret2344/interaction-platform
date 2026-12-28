#!/usr/bin/env python3
"""Add or remove two opt-in synthetic members through the local development API."""
import argparse
import http.client
import json
import os
from pathlib import Path
import re
import secrets
import stat

ROOT = Path(__file__).resolve().parents[1]
CONFIG = ROOT / '.env'
RUNTIME = ROOT / '.runtime'
ACCOUNTS = RUNTIME / 'demo-accounts.json'
ORIGIN = 'http://127.0.0.1:5173'


def require(valid, reason):
    if not valid:
        raise SystemExit(reason)


class Client:
    def __init__(self):
        self.cookie = ''

    def call(self, method, path, body=None, allow_missing=False):
        headers = {'Content-Type': 'application/json', 'X-Yours-Remotely-Client': '1', 'Origin': ORIGIN}
        if self.cookie:
            headers['Cookie'] = self.cookie
        # Connect directly to loopback. Do not follow redirects or use proxy settings.
        conn = http.client.HTTPConnection('127.0.0.1', 5173, timeout=10)
        try:
            conn.request(method, '/api/v1' + path, None if body is None else json.dumps(body), headers)
            res = conn.getresponse()
            raw = res.read(131072)
            require(res.getheader('Content-Type', '').startswith('application/json'), 'Expected the local JSON API')
            result = json.loads(raw)
            if allow_missing and res.status == 401 and result.get('error') == 'invalid_credentials':
                return None
            require(200 <= res.status < 300, f'{method} {path.split("/")[1]} failed with HTTP {res.status}. '
                    'Keep the private file and use --remove to clean up. A 429 requires waiting for the quota to renew.')
            if res.getheader('Set-Cookie'):
                self.cookie = res.getheader('Set-Cookie').split(';')[0]
            return result
        finally:
            conn.close()


def create():
    require(not ACCOUNTS.exists(), 'A demo already exists. Use --remove first.')
    accounts = [{'handle': f'demo_{name.lower()}_{secrets.token_hex(6)}', 'password': secrets.token_hex(20)}
                for name in ('Sam', 'Mika')]
    # Reserve the file before registering anything. Interrupted setup remains recoverable.
    with os.fdopen(os.open(ACCOUNTS, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600), 'w') as stream:
        json.dump(accounts, stream, indent=2)
        stream.write('\n')
        stream.flush()
        os.fsync(stream.fileno())
    sam, mika = Client(), Client()
    for client, login, name in zip([sam, mika], accounts, ['Sam', 'Mika']):
        client.call('POST', '/auth/register', {**login, 'displayName': name, 'locale': 'en'})
        profile = client.call('GET', '/me')
        require(profile['handle'] == login['handle'] and not profile['devices'], 'Unexpected account state')
    pair = sam.call('POST', '/connections', {'handle': accounts[1]['handle']})['id']
    mika.call('PATCH', '/connections/' + pair, {'accept': True})
    sam.call('POST', '/groups', {'label': 'Coffee club', 'connectionIds': [pair]})
    sam.call('PATCH', '/me', {'displayName': 'Sam', 'locale': 'en', 'rewardsEnabled': True, 'safetyRevision': 0})
    sam.call('POST', '/rewards', {'label': 'Choose a movie', 'cost': 8, 'achievement': False})
    sam.call('POST', '/rewards', {'label': 'First steps', 'cost': 5, 'achievement': True})
    sam.call('POST', '/rewards/points', {'requestId': secrets.token_hex(16), 'amount': 5, 'label': 'Took a walk'})
    for file, label in [('water-break', 'Water break'), ('quiz-break', 'Quick quiz')]:
        definition = json.loads((ROOT / 'contracts/examples' / (file + '.json')).read_text(encoding='utf-8'))
        sam.call('POST', '/flows', {'label': label, 'definition': definition})
    people = sam.call('GET', '/connections')
    require(len(people['groups']) == 1 and len(people['connections']) == 1
            and people['connections'][0]['status'] == 'friends' and not people['connections'][0]['grants']
            and len(sam.call('GET', '/flows')['flows']) == 2 and sam.call('GET', '/rewards')['balance'] == 5,
            'Demo setup verification failed')
    for client in (sam, mika):
        client.call('POST', '/auth/logout', {})
    print('Created two synthetic friends. Open .runtime/demo-accounts.json privately for their sign-ins.')
    print('Sam has a group, two example flows, five points and two reward definitions. No sharing is enabled.')


def remove():
    require(ACCOUNTS.is_file() and not ACCOUNTS.is_symlink() and ACCOUNTS.stat().st_size < 2048,
            'No private demo file found.')
    if os.name == 'posix':
        info = ACCOUNTS.stat()
        require(info.st_uid == os.getuid() and stat.S_IMODE(info.st_mode) & 0o077 == 0,
                'Demo credentials must be private to the local user.')
    accounts = json.loads(ACCOUNTS.read_text(encoding='utf-8'))
    require(isinstance(accounts, list) and len(accounts) == 2, 'Unexpected demo file')
    for account, name in zip(accounts, ('sam', 'mika')):
        require(isinstance(account, dict) and set(account) == {'handle', 'password'}
                and re.fullmatch('demo_' + name + '_[a-f0-9]{12}', account['handle'])
                and re.fullmatch('[a-f0-9]{40}', account['password']), 'Invalid demo account')
    removed = 0
    for account in accounts:
        client = Client()
        if client.call('POST', '/auth/login', account, allow_missing=True) is None:
            continue  # An interrupted setup or partial removal may leave just one synthetic account.
        profile = client.call('GET', '/me')
        require(profile['handle'] == account['handle'], 'Refusing to delete an unexpected account')
        require(client.call('DELETE', '/me', {'password': account['password']})['deleted'], 'Deletion not confirmed')
        removed += 1
    ACCOUNTS.unlink()
    print(f'Deleted {removed} synthetic accounts and removed the local file.')
    if removed < 2:
        print('Other demo sign-ins were invalid or already removed. No additional account was deleted.')


parser = argparse.ArgumentParser(description=__doc__)
actions = parser.add_mutually_exclusive_group(required=True)
actions.add_argument('--create', action='store_true')
actions.add_argument('--remove', action='store_true')
args = parser.parse_args()
require(CONFIG.is_file(), 'Initialize the local stack first.')
settings = dict(line.split('=', 1) for line in CONFIG.read_text(encoding='utf-8').splitlines()
                if line and not line.startswith('#') and '=' in line)
require(settings.get('APP_ENV') == 'dev' and settings.get('APP_ORIGIN') == ORIGIN, 'Only local development is supported.')
RUNTIME.mkdir(mode=0o700, exist_ok=True)
require(not RUNTIME.is_symlink(), 'Refusing a linked runtime directory.')
if os.name == 'posix':
    info = RUNTIME.stat()
    require(info.st_uid == os.getuid() and stat.S_IMODE(info.st_mode) & 0o077 == 0,
            'Restrict .runtime to your user before continuing.')
try:
    require(Client().call('GET', '/health').get('status') == 'ready', 'Start the local service first.')
    create() if args.create else remove()
except (OSError, http.client.HTTPException, ValueError, TypeError, KeyError) as error:
    raise SystemExit(f'Local demo failed ({type(error).__name__}). Check the service and private demo file.') from None
