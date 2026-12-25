"""Drive the real offline Playground in an isolated X11 session. See scripts/verify-tray."""
from contextlib import contextmanager
import json
import os
from pathlib import Path
import shutil
import subprocess as sp
from time import monotonic, sleep

home = Path.home()
if (os.getenv('IP_ISOLATED_TRAY') != '1' or not home.name.startswith('ip-tray-')
        or os.getenv('PULSE_SERVER') != f'unix:{home}/pulse-test'):
    raise SystemExit('Use ./scripts/verify-tray --playground.')
catalog = json.loads((Path(__file__).resolve().parents[1] / 'contracts/catalog.v1.json')
                     .read_text(encoding='utf-8'))['interactions']
capture = ['magick', 'import'] if shutil.which('magick') else ['import']
main = '^Interaction Platform$'
preview = '^Preview.*Interaction Platform$'


def require(valid, detail):
    if not valid:
        raise RuntimeError(detail)


def x(*args):
    return sp.check_output(['xdotool', *map(str, args)], text=True, timeout=4).strip()


def window(title):
    # Xfwm may remove a window while xdotool walks the tree. Retry that specific transient race.
    for _ in range(3):
        result = sp.run(['xdotool', 'search', '--onlyvisible', '--name', title],
                        stdout=sp.PIPE, stderr=sp.PIPE, text=True, timeout=3)
        if 'BadWindow' not in result.stderr:
            require(result.returncode in (0, 1) and not result.stderr, 'X11 search failed')
            return result.stdout.strip()
        sleep(.05)
    raise RuntimeError('X11 window list did not settle')


def wait(predicate, detail, seconds=4):
    until = monotonic() + seconds
    while monotonic() < until:
        result = predicate()
        if result:
            return result
        sleep(.05)
    raise RuntimeError(detail)


def click(left, top, target=None, repeat=1):
    options = ['--window', target] if target else []
    x('mousemove', *options, left, top, 'click', '--repeat', repeat, '--delay', '90', '1', 'mousemove', 45, 70)
    sleep(.16)


def words(target):
    data = sp.check_output([*capture, '-window', target, '-resize', '200%', 'png:-'], timeout=5)
    result = sp.run(['tesseract', 'stdin', 'stdout', '-l', 'eng', '--psm', '6'], input=data, timeout=6,
                    stdout=sp.PIPE, stderr=sp.DEVNULL, check=True, env={**os.environ, 'OMP_THREAD_LIMIT': '1'})
    return ' '.join(result.stdout.decode().lower().split())


def select(kind):
    click(448, 250 + 42 * list(catalog).index(kind))


def selected_effect():
    # Detect the checked radio's filled ring across the three equal columns in
    # the isolated default-theme window. No fonts, popup menus or key timing.
    width = 551
    data = sp.check_output([*capture, '-window', 'root', '-crop', f'{width}x95+630+303',
                            '-depth', '8', 'rgb:-'], timeout=5)
    for column in range(3):
        ys = []
        for y in range(95):
            for x in range(185 * column, 185 * column + 21):
                pos = (width * y + x) * 3
                r, g, b = data[pos:pos + 3]
                if r < 70 and g > 75 and b > 165 and b - g > 45:
                    ys.append(y)
        if len(ys) > 85:
            return column, 303 + ys[len(ys) // 2]
    return None


def choose_effect(name):
    index = catalog['sound']['fields']['clip']['options'].index(name)
    _, y = wait(selected_effect, 'No selected sound effect')
    click(640 + index * 185, y)
    wait(lambda: (selected_effect() or (-1,))[0] == index, f'Could not select {name}')


def launch():
    # The primary button follows the editor. Its vertical position depends on the selected module.
    strip = sp.check_output([*capture, '-window', 'root', '-crop', '1x480+639+301', '-depth', '8', 'rgb:-'], timeout=5)
    ys = [301 + i // 3 for i in range(0, len(strip), 3) if strip[i:i + 3] == bytes.fromhex('604bdb')]
    require(len(ys) >= 30, 'Run preview button is outside the visible viewport')
    click(675, ys[len(ys) // 2])
    target = wait(lambda: window(preview), 'Missing preview')
    sleep(.18)
    return target


def check_preview(kind, target, clip='chime'):
    actual = words(target)
    allowed = catalog['random']['examples']['en']['pool'] if kind == 'random' else [kind]
    require(any(catalog[k]['title']['en'].lower() in actual for k in allowed), f'Incorrect {kind} card')
    require('emergency stop' in actual and 'dismiss' in actual, f'Missing {kind} safety actions')
    require('shared' not in actual, 'A private preview should not say it shares data')
    example = catalog[kind]['examples']['en']
    if kind == 'message':
        require('thinking of you' in actual, 'Missing message')
        click(63, 165, target)
    elif kind == 'typing':
        click(64, 250, target)
        require(window(preview), 'Empty typing submission was accepted')
        click(110, 165, target)
        x('type', '--delay', '15', example['phrase'])
        sleep(.15)
        click(64, 250, target)
    elif kind == 'quiz':
        click(229, 210, target)
        require('correct' in words(target), 'Incorrect quiz response')
        click(64, 194, target)
    elif kind == 'choice':
        click(229, 165, target)
    elif kind == 'click':
        click(221, 155, target, example['target'] - 1)
        require(window(preview), 'Challenge ended before the target')
        click(221, 155, target)
    elif kind == 'task':
        click(90, 165, target)
    elif kind == 'points':
        require('teamwork' in actual, 'Missing reward label')
        click(82, 212, target)
    elif kind == 'sound':
        # Read the exact public effect name from the accessible window title. OCR on a
        # four-letter string such as "Bell" varies with host fonts and rasterization.
        title = x('getwindowname', target).lower()
        require(f' · {clip} · ' in title, f'Expected {clip} in the active preview, saw {title}')
        # Wait for playback through a private, low-latency virtual sink. No speakers are used.
        wait(lambda: 'sound played' in words(target), 'Effect did not play', 3)
        require(x('getwindowname', target).lower() == title, 'Effect changed during playback')
        x('key', 'Escape')
    else:
        if kind in ('focus', 'countdown'):
            require('leave at any time' in actual, 'Missing timer exit hint')
        x('key', 'Escape')
    wait(lambda: not window(preview), f'{kind} did not close')
    print(f'Passed {kind}', flush=True)


def check_compact():
    # Keep an in-progress draft alive as the type list becomes a dropdown and back.
    main_window = window(main)
    x('windowsize', '--sync', main_window, 616, 364)
    sleep(.4)
    compact = words(main_window)
    require('emergency stop' in compact and 'exit' in compact, 'Safety actions missing at compact size')
    click(180, 287, main_window)
    x('key', 'ctrl+a')
    x('type', '--delay', '12', 'A quiet moment')
    x('windowsize', '--sync', main_window, 1080, 732)
    sleep(.4)
    target = launch()
    require('a quiet moment' in words(target), 'Resizing lost an unfinished preview')
    x('key', 'Escape')
    wait(lambda: not window(preview), 'Resized preview did not close')
    print('Passed compact layout, safety controls and draft preservation', flush=True)


def checks(app):
    require(x('getdisplaygeometry') == '1366 850', 'Unexpected display geometry')
    wait(lambda: window(main), 'Main window not shown', 8)
    sleep(.55)
    click(238, 270)
    sleep(.35)
    check_compact()
    for kind in catalog:
        select(kind)
        check_preview(kind, launch())
    select('sound')
    for clip in ['bell', 'pop']:
        choose_effect(clip)
        check_preview('sound', launch(), clip)
    choose_effect('chime')
    launch()
    require(active_audio(), 'Missing active audio stream')
    x('key', 'Escape')
    wait(lambda: not window(preview) and not active_audio(), 'Dismissal did not stop audio', .9)
    select('focus')
    target = launch()
    click(379, 325, target)
    wait(lambda: not window(preview), 'Emergency stop did not close preview')
    sleep(.3)
    settings = json.loads((home / 'data/InteractionPlatform/preferences.json').read_text(encoding='utf-8'))
    require(settings['safety']['paused'] and settings['safety']['linksOff'], 'Emergency stop did not persist')
    click(249, 797)
    require(app.wait(timeout=4) == 0, 'Exit failed')
    print('Passed audio cancellation, offline emergency stop and explicit Exit')


def active_audio():
    return bool(sp.check_output(['pactl', 'list', 'short', 'sink-inputs'], timeout=2).strip())


@contextmanager
def process(args):
    with sp.Popen(args, stdout=sp.DEVNULL, stderr=sp.DEVNULL) as proc:
        try:
            yield proc
        finally:
            if proc.poll() is None:
                proc.terminate()
                try:
                    proc.wait(timeout=3)
                except sp.TimeoutExpired:
                    proc.kill()


audio = ['pulseaudio', '--daemonize=no', '--exit-idle-time=-1', '--use-pid-file=false', '-n',
         '--load=module-null-sink sink_name=isolated norewinds=1',
         f'--load=module-native-protocol-unix socket={home}/pulse-test']
if os.getenv('PULSE_MODULE_PATH'):
    audio.append('--dl-search-path=' + os.environ['PULSE_MODULE_PATH'])
with process(audio):
    wait(lambda: (home / 'pulse-test').exists(), 'Private PulseAudio server unavailable')
    require('isolated' in sp.check_output(['pactl', 'list', 'short', 'sinks'], text=True), 'Missing virtual sink')
    require(not window(main), 'Unexpected running instance')
    with process([os.environ['IP_NATIVE']]) as desktop:
        checks(desktop)
