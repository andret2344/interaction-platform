"""Exercise Avalonia on a private display without changing host DPI or system time."""
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import secrets
import shutil
import subprocess as sp
from threading import Thread
from time import monotonic, sleep, time

home = Path(os.environ['HOME'])
if os.environ.get('YR_ISOLATED_TRAY') != '1' or not home.name.startswith('yr-tray-'):
    raise SystemExit('Run only via scripts/verify-tray --scaling')
capture = ['magick', 'import'] if shutil.which('magick') else ['import']
exe = os.environ['YR_NATIVE']
main = '^Yours Remotely$'
preview = '^Preview.*Yours Remotely$'


def x(*args):
    return sp.check_output(['xdotool', *map(str, args)], text=True, timeout=6).strip()


def visible(title):
    result = sp.run(['xdotool', 'search', '--onlyvisible', '--name', title], capture_output=True, text=True, timeout=4)
    return result.stdout.strip()


def wait(predicate, step):
    deadline = monotonic() + 12
    while monotonic() < deadline:
        found = predicate()
        if found:
            return found
        sleep(.1)
    raise RuntimeError(step)


def size(target):
    fields = dict(line.split('=') for line in x('getwindowgeometry', '--shell', target).splitlines())
    return int(fields['WIDTH']), int(fields['HEIGHT'])


def registered():
    response = sp.check_output(['gdbus', 'call', '--session', '--dest', 'org.kde.StatusNotifierWatcher',
        '--object-path', '/StatusNotifierWatcher', '--method', 'org.freedesktop.DBus.Properties.Get',
        'org.kde.StatusNotifierWatcher', 'RegisteredStatusNotifierItems'], text=True, timeout=4)
    return 'StatusNotifierItem' in response


def words(target, crop=None):
    region = ['-crop', crop, '+repage'] if crop else []
    png = sp.check_output([*capture, '-window', target, *region, '-resize', '150%', 'png:-'], timeout=8)
    read = sp.run(['tesseract', 'stdin', 'stdout', '-l', 'eng', '--psm', '6'], input=png,
                  stdout=sp.PIPE, stderr=sp.DEVNULL, check=True, timeout=10)
    return ' '.join(read.stdout.decode().lower().split())


def stop_child(app):
    # A failed assertion must not disappear behind Popen.__exit__ waiting on a stuck UI.
    if app.poll() is not None:
        return
    app.terminate()
    try:
        app.wait(timeout=3)
    except sp.TimeoutExpired:
        app.kill()


def run(scale):
    def px(value):
        return round(value * scale)

    folder = home / 'data' / str(px(100))
    folder.mkdir()
    env = dict(os.environ, XDG_DATA_HOME=str(folder), AVALONIA_GLOBAL_SCALE_FACTOR=str(scale))
    prefs = folder / 'YoursRemotely/preferences.json'
    with sp.Popen([exe], env=env) as app:
        try:
            window = wait(lambda: visible(main), 'Main window not shown')
            sleep(.6)

            def click(left, top):
                x('mousemove', '--window', window, px(left), px(top), 'click', '1')
                sleep(.25)

            def label(text, left, top, width, height):
                region = f'{px(width)}x{px(height)}+{px(left)}+{px(top)}'
                wait(lambda: text in words(window, region), 'Missing ' + text)

            width, height = size(window)
            assert abs(width - px(1080)) <= 2 and abs(height - px(732)) <= 2, (scale, width, height)
            label('welcome back', 424, 127, 289, 57)
            label('emergency stop', 884, 16, 186, 55)
            click(505, 406)
            label('join yours remotely', 424, 127, 345, 57)
            click(103, 262)
            label('settings', 228, 15, 188, 62)
            label('appearance', 242, 90, 321, 54)

            def surface():
                return sp.check_output([*capture, '-window', window, '-crop',
                    f'1x1+{px(5)}+{px(5)}', '-depth', '8', 'rgb:-'], timeout=5).hex()

            assert surface() == 'ffffff'
            click(555, 178)
            x('key', 'End', 'Return')
            wait(lambda: surface() == '1c2132', 'Dark theme did not update existing window')
            click(555, 178)
            x('key', 'Home', 'Return')
            wait(lambda: surface() == 'ffffff', 'System theme did not restore existing window')
            click(99, 165)
            label('playground', 222, 13, 235, 55)
            # Locate the actual painted primary action, independent of platform text metrics.
            def button():
                strip = sp.check_output([*capture, '-window', window, '-crop',
                    f'1x{px(534)}+{px(496)}+{px(182)}', '-depth', '8', 'rgb:-'], timeout=5)
                ys = [n // 3 for n in range(0, len(strip), 3) if strip[n:n+3] == bytes.fromhex('604bdb')]
                return 182 + ys[len(ys)//2] / scale if len(ys) > px(18) else None

            click(525, wait(button, 'Run preview action was clipped'))
            target = wait(lambda: visible(preview), 'Preview did not open')
            sleep(.35)
            assert abs(size(target)[0] - min(px(660), 2360 * .58)) <= 2, (scale, size(target))
            assert 'thinking' in words(target) and 'dismiss' not in words(target)
            x('key', 'Escape')
            sleep(.12)
            assert visible(preview) == target, 'Escape must not dismiss an effect'
            click(995, 117)
            wait(lambda: not visible(preview), 'Playground could not stop message')
            click(310, 168)
            click(525, wait(button, 'Overlay action was clipped'))
            target = wait(lambda: visible(preview), 'Overlay did not open')
            sleep(.32)
            assert abs(size(target)[0] - min(px(900), 2360 * .52)) <= 2, (scale, size(target))
            assert 'emergency stop' not in words(target)
            label('emergency stop', 884, 16, 186, 55)
            click(995, 117)
            wait(lambda: not visible(preview), 'Playground could not stop overlay')
            x('windowsize', '--sync', window, px(850), px(555))
            sleep(.3)
            x('windowminimize', window)
            wait(lambda: not visible(main), 'Failed to minimize to tray')
            sp.run([exe], check=True, timeout=5, env=env)
            assert wait(lambda: visible(main), 'Tray did not restore') == window
            sleep(.35)
            assert abs(size(window)[0] - px(850)) <= 2
            assert 'emergency stop' in words(window)
            x('windowactivate', '--sync', window)
            label('exit', 6, 498, 62, 54)
            click(36, 524)
            assert app.wait(timeout=5) == 0
            saved = json.loads(prefs.read_text(encoding='utf-8'))['mainWindow']
            assert abs(saved['width'] - 850) <= 2 and abs(saved['height'] - 555) <= 2
        finally:
            stop_child(app)
    wait(lambda: not registered(), 'Previous tray item remained after Exit')
    # A stationary pointer can trigger a tooltip over Exit while the compact sidebar is loading.
    x('mousemove', 8, 8)
    with sp.Popen([exe, '--startup'], env=env) as app:
        try:
            wait(registered, 'Sign-in startup did not register a tray icon')
            assert app.poll() is None and not visible(main), 'Sign-in startup should use the tray'
            sp.run([exe, '--startup'], check=True, timeout=5, env=env)
            assert sp.run([exe, '--other'], timeout=5, env=env).returncode == 2
            assert not visible(main), 'Duplicate sign-in or invalid launch unexpectedly restored the window'
            sp.run([exe], check=True, timeout=5, env=env)
            window = wait(lambda: visible(main), 'Restart did not restore window')
            x('windowactivate', '--sync', window)
            label('exit', 6, 498, 62, 54)
            width, height = size(window)
            assert abs(width - px(850)) <= 2 and abs(height - px(555)) <= 2, (width, height)
            click(36, 524)
            assert app.wait(timeout=5) == 0
        finally:
            stop_child(app)
    if scale == 1.5:
        # A partial but well-formed file must not start an unattended receiver.
        wait(lambda: not registered(), 'Previous tray item remained before recovery test')
        damaged = json.loads(prefs.read_text(encoding='utf-8'))
        del damaged['safety']['paused']
        prefs.write_text(json.dumps(damaged), encoding='utf-8')
        with sp.Popen([exe, '--startup'], env=env) as app:
            try:
                window = wait(lambda: visible(main), 'Incomplete safety state was hidden in the tray')
                x('windowactivate', '--sync', window)
                label('paused here', 242, 82, 660, 44)
                label('emergency stop', 884, 16, 186, 55)
                label('exit', 6, 664, 187, 56)
                click(98, 691)
                assert app.wait(timeout=5) == 0
                recovered = json.loads(prefs.read_text(encoding='utf-8'))
                assert recovered['safety']['paused'] and recovered['safety']['linksOff']
                assert not recovered['permissions'] and not recovered['encryptedDevice']
            finally:
                stop_child(app)
        print('Passed visible, paused sign-in startup with incomplete safety state', flush=True)
    print(f'Passed {px(100)}% sign-in, registration, themes, preview, overlay, safety, tray and restart', flush=True)


class ClockFixture(BaseHTTPRequestHandler):
    """Only simulate enrollment and an unusable ticket. No real account, mail or persistent secrets."""
    def log_message(self, *args):
        pass

    def reply(self, status, **body):
        data = json.dumps(body).encode()
        self.send_response(status)
        self.send_header('Content-Type', 'application/json')
        self.send_header('Content-Length', str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def do_GET(self):
        if self.path == '/ws':
            self.server.upgrade = True
        self.reply(503, error='unavailable')

    def do_POST(self):
        length = int(self.headers.get('Content-Length', 0))
        if not 0 < length <= 4096:
            return self.reply(400, error='invalid_request')
        body = json.loads(self.rfile.read(length))
        if self.path == '/api/v1/devices/enroll':
            self.reply(201, id=secrets.token_hex(16), label=body['label'], expires=int(time()) + 86400,
                       token='d_' + secrets.token_urlsafe(32), accountToken='a_' + secrets.token_urlsafe(32),
                       permissions=[])
        elif self.path == '/api/v1/socket/ticket':
            self.server.tickets += 1
            self.reply(200, version=1, ticket='t_' + secrets.token_urlsafe(32), expiresIn=15,
                       serverTimeMs=int((time() + self.server.offset) * 1000))
        else:
            self.reply(503, error='unavailable')


def clock_notice(language, offset, guidance, stop):
    folder = home / 'data' / language
    folder.mkdir()
    with ThreadingHTTPServer(('127.0.0.1', 0), ClockFixture) as service:
        service.offset, service.tickets, service.upgrade = offset, 0, False
        Thread(target=service.serve_forever, daemon=True).start()
        origin = f'http://127.0.0.1:{service.server_port}'
        # A misbuilt client must fail locally, even if it ignores the loopback override.
        env = dict(os.environ, XDG_DATA_HOME=str(folder), YR_TEST_DESKTOP_ORIGIN=origin,
                   https_proxy=origin, HTTPS_PROXY=origin, no_proxy='127.0.0.1', NO_PROXY='127.0.0.1',
                   LANG=language + '.UTF-8', LC_ALL=language + '.UTF-8')
        with sp.Popen([exe], env=env, stdout=sp.DEVNULL, stderr=sp.DEVNULL) as app:
            try:
                window = wait(lambda: visible(main), 'Sign-in not visible')
                wait(registered, 'Tray unavailable')
                sleep(.8)
                x('windowactivate', '--sync', window)
                for left, top in [(602, 229), (611, 303)]:
                    x('mousemove', '--window', window, left, top, 'click', '1')
                    sp.run(['xdotool', 'type', '--delay', '13', '--file', '-'],
                           input=secrets.token_hex(10).encode(), check=True, timeout=5)
                x('key', 'Return')
                wait(lambda: service.tickets >= 2, 'Expected a fresh clock measurement on retry')
                wait(lambda: guidance in words(window, '860x180+215+62'), 'Missing clock guidance')

                def compact_controls():
                    text = words(window, f'{size(window)[0] - 75}x225+75+0')
                    return guidance in text and stop in text

                for width, height in [(850, 555), (616, 364)]:
                    x('windowsize', '--sync', window, width, height)
                    wait(lambda: size(window) == (width, height), 'Failed to resize dashboard')
                    wait(compact_controls, 'Clock guidance or emergency control clipped')
                assert registered() and not service.upgrade
                x('windowsize', '--sync', window, 850, 555)
                sleep(.3)
                x('mousemove', '--window', window, 36, 524, 'click', '1')
                assert app.wait(timeout=6) == 0
            finally:
                stop_child(app)
                service.shutdown()
    wait(lambda: not registered(), 'Tray item remained after Exit')
    print(f'Passed {language} clock warning, retry, compact safety controls and Exit', flush=True)


assert x('getdisplaygeometry') == '2360 1620'
for factor in (1, 1.25, 1.5, 1.75, 2):
    run(factor)
clock_notice('en_US', 600, 'synchronize your system clock', 'emergency stop')
clock_notice('pl_PL', -600, 'zsynchronizuj zegar', 'zatrzymaj')
