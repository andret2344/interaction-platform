"""Drive the real offline Playground in an isolated X11 session. See scripts/verify-tray."""
from contextlib import contextmanager
import json
import os
from pathlib import Path
import shutil
import subprocess as sp
from time import monotonic, sleep

home = Path.home()
if (os.getenv('YR_ISOLATED_TRAY') != '1' or not home.name.startswith('yr-tray-')
        or os.getenv('PULSE_SERVER') != f'unix:{home}/pulse-test'):
    raise SystemExit('Use ./scripts/verify-tray --playground.')
catalog = json.loads((Path(__file__).resolve().parents[1] / 'contracts/catalog.v1.json')
                     .read_text(encoding='utf-8'))['interactions']
capture = ['magick', 'import'] if shutil.which('magick') else ['import']
main = '^Yours Remotely$'
preview = '^Preview.*Yours Remotely$'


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


def words(target, crop=None):
    region = ['-crop', crop, '+repage'] if crop else []
    data = sp.check_output([*capture, '-window', target, *region, '-resize', '200%', 'png:-'], timeout=5)
    result = sp.run(['tesseract', 'stdin', 'stdout', '-l', 'eng', '--psm', '6'], input=data, timeout=6,
                    stdout=sp.PIPE, stderr=sp.DEVNULL, check=True, env={**os.environ, 'OMP_THREAD_LIMIT': '1'})
    return ' '.join(result.stdout.decode().lower().split())


# Locations in the fixed-size private display. Verify the painted selection on every change.
menu = dict(message=242, overlay=276, sound=310, reaction=344, open_tab=378, image_overlay=412,
            typing=476, quiz=510, click=544, choice=578, keyboard_mess=612, countdown=676, task=710, focus=744)


def pixels(area):
    return sp.check_output([*capture, '-window', window(main), '-crop', area, '+repage',
                            '-depth', '8', 'rgb:-'], timeout=6)


def select(kind):
    y = menu[kind]
    click(448, y)
    wait(lambda: pixels(f'1x1+429+{y - 107}') == bytes.fromhex('eeebff'), f'Missing {kind} editor')
    sleep(.22)


def trigger():
    # Ignore the two-pixel selection outline on toggles. The Run button is at least 36 DIPs high.
    def button():
        strip = pixels('1x545+496+177')
        ys = [177 + i // 3 for i in range(0, len(strip), 3) if strip[i:i + 3] == bytes.fromhex('604bdb')]
        return ys[len(ys) // 2] if len(ys) >= 28 else None
    y = wait(button, 'Run preview button is outside the visible viewport')
    x('mousemove', '--window', window(main), 536, y, 'click', '1', 'mousemove', 45, 70)


def launch():
    before = set(window(preview).splitlines())
    trigger()
    found = wait(lambda: set(window(preview).splitlines()) - before, 'Missing effect')
    sleep(.32)
    return found.pop()


def geometry(target):
    fields = dict(line.split('=') for line in x('getwindowgeometry', '--shell', target).splitlines())
    return tuple(int(fields[k]) for k in ('X', 'Y', 'WIDTH', 'HEIGHT'))


def stop_all():
    click(1145, 224)
    wait(lambda: not window(preview), 'Stop all did not close the active effects')
    sleep(.28)


def check_compact():
    # Keep an in-progress draft alive as the type list becomes a dropdown and back.
    main_window = window(main)
    x('windowsize', '--sync', main_window, 616, 364)
    sleep(.45)
    compact = words(main_window)
    require('emergency stop' in compact and 'exit' in compact, 'Safety actions missing at compact size')
    click(180, 311, main_window)
    x('key', 'ctrl+a')
    x('type', '--delay', '12', 'A quiet moment')
    x('windowsize', '--sync', main_window, 1080, 732)
    sleep(.5)
    target = launch()
    require('a quiet moment' in words(target), 'Resizing lost an unfinished preview')
    stop_all()
    print('Passed compact layout, safety controls and draft preservation', flush=True)


def check_visuals():
    select('message')
    click(707, 468)  # centered horizontally, aligned to the top
    target = launch()
    require('thinking of you' in words(target), 'Missing message')
    require(geometry(target)[1] < 105, 'Explicit position ignored')
    x('key', 'Escape')
    require(window(preview) == target, 'Escape dismissed a passive message')
    select('reaction')
    single = launch()
    require(geometry(single)[2:] == (192, 192), 'Single reaction must only show an emoji')
    click(1151, 272)
    wait(lambda: window(preview) == single, 'Individual stop also cancelled another effect')
    select('message')
    launch()
    require(len(window(preview).splitlines()) == 2, 'Multiple previews did not coexist')
    stop_all()
    select('overlay')
    for column, left in enumerate([758, 1047]):
        click(left, 456)
        effect = launch()
        require(geometry(effect)[2] > 685, 'Expected a large text overlay')
        color = sp.check_output([*capture, '-window', effect, '-crop', '1x1+44+40', '-depth', '8', 'rgb:-'])
        if column == 0:
            previous = color
        else:
            require(previous != color, 'Style selection did not change the overlay')
        stop_all()
    for location in (898, 1092):
        select('reaction')
        click(location, 455)
        target = launch()
        require(geometry(target)[2:] == (1366, 850), 'Animated emoji did not span the display')
        stop_all()
    for kind in ('countdown', 'focus'):
        select(kind)
        target = launch()
        require('dismiss' not in words(target), 'Unexpected window chrome')
        stop_all()
    print('Passed placement, simultaneous previews, individual and grouped stop, swatches, emoji and timers', flush=True)


def check_challenges():
    for kind in ('typing', 'quiz', 'choice', 'task', 'click'):
        select(kind)
        example = catalog[kind]['examples']['en']
        target = launch()
        if kind == 'typing':
            require('10:00' not in words(target), 'Default typing showed a countdown')
            click(105, 111, target)
            x('key', 'Escape', 'alt+F4')
            sleep(.25)
            require(window(preview) == target, 'Ordinary window controls dismissed the challenge')
            click(105, 111, target)
            x('type', '--delay', '15', example['phrase'][:-1])
            require(window(preview) == target, 'Incomplete phrase accepted')
            x('type', example['phrase'][-1])
        elif kind == 'quiz':
            click(229, 151, target)
            wait(lambda: 'correct' in words(target), 'Incorrect quiz response')
            click(70, 141, target)
        elif kind == 'choice':
            click(229, 106, target)
        elif kind == 'task':
            click(90, 106, target)
        else:
            for i in range(example['target']):
                previous = geometry(target)
                left, top, width, height = previous
                require((width, height) == (156, 68) and left >= 0 and top >= 0 and
                        left + width <= 1366 and top + height <= 850, 'Button outside desktop')
                click(73, 31, target)
                if i < example['target'] - 1:
                    require(window(preview) == target, 'Tap challenge ended before target')
                    wait(lambda: geometry(target) != previous, 'Button did not move between taps')
        wait(lambda: not window(preview), f'{kind} did not finish')
        print(f'Passed {kind}', flush=True)


def check_audio():
    select('sound')
    require('duration' not in words(window(main)), 'Sound should have no timer input')
    for clip in ('bell', 'pop', 'chime'):
        index = catalog['sound']['fields']['clip']['options'].index(clip)
        click(713 + 183 * index, 377)
        # Verify the selected effect by its purple outline, independently of localized text.
        def selected():
            line = pixels(f'90x6+{539 + 183 * index}+250')
            return line.count(bytes.fromhex('5d48d4')) > 65
        wait(selected, f'Could not select {clip}')
        trigger()
        wait(active_audio, 'Playback never reached the private audio sink', 2)
        require(not window(preview), 'Sound opened a window')
        if clip == 'chime':
            click(1145, 224)
            wait(lambda: not active_audio(), 'Stop all did not interrupt audio', .9)
        else:
            wait(lambda: not active_audio(), f'{clip} did not finish in time', 3)
        sleep(.45)
    print('Passed all three audio clips without a popup, natural playback and cancellation', flush=True)


def check_extra():
    select('keyboard_mess')
    trigger()
    wait(lambda: 'practice field' in words(window(main), '535x52+485+176'), 'No local practice field')
    require(not window(preview), 'Keyboard mess showed an extra window')
    x('type', '--delay', '30', 'aaaaaaaa 12345678 + !!')
    click(1151, 272)
    wait(lambda: 'no active effects' in words(window(main), '245x51+477+85'), 'Practice session did not stop')

    select('open_tab')
    marker = home / 'browser-result'
    click(686, 378)
    x('type', '--delay', '18', 'http://example.org/')
    trigger()
    wait(lambda: 'without a login' in words(window(main), '550x48+485+295'), 'Unsafe URL not rejected')
    require(not marker.exists(), 'Insecure URL reached the launcher')
    click(686, 378)
    x('key', 'ctrl+a')
    x('type', '--delay', '18', 'https://example.org/')
    trigger()
    wait(marker.exists, 'Expected one handoff to the test browser')
    sleep(.36)
    require(marker.read_text() == 'ok' and not window(preview), 'Unexpected browser action or popup')

    select('image_overlay')
    click(710, 377)
    image = Path(os.environ['YR_NATIVE']).parents[3] / 'Assets/app.png'
    require(image.is_file(), 'Missing image fixture')
    wait(lambda: x('getactivewindow') != window(main), 'Native file dialog did not open', 8)
    sleep(.7)
    x('key', 'ctrl+l')
    sleep(.35)
    x('type', '--delay', '10', str(image))
    sleep(.4)
    x('key', 'Return')
    wait(lambda: 'resized pixels' in words(window(main), '540x43+485+403'), 'Local image picker did not import the PNG', 10)
    target = launch()
    require(geometry(target)[2:] == (1366, 850), 'Watermark did not span the display')
    select('message')  # The watermark must be transparent to pointer targeting.
    require(window(preview) == target, 'Clicking through the watermark closed it')
    stop_all()
    print('Passed inline practice, guarded browser handoff, PNG import and click-through watermark', flush=True)


def checks(app):
    require(set(menu) == set(catalog), 'Playground coverage does not match the catalog')
    require(x('getdisplaygeometry') == '1366 850', 'Unexpected display geometry')
    wait(lambda: window(main), 'Main window not shown', 18)
    wait(lambda: 'welcome back' in words(window(main)), 'Sign-in form not rendered', 10)
    click(238, 270)
    wait(lambda: pixels('1x1+429+135') == bytes.fromhex('eeebff'), 'Playground did not load', 10)
    check_compact()
    check_visuals()
    check_challenges()
    check_audio()
    check_extra()
    select('focus')
    launch()
    select('message')
    launch()
    click(1135, 150)
    wait(lambda: not window(preview), 'Emergency stop did not close all effects')
    sleep(.4)
    settings = json.loads((home / 'data/YoursRemotely/preferences.json').read_text(encoding='utf-8'))
    require(settings['safety']['paused'] and settings['safety']['linksOff'], 'Emergency stop did not persist')
    click(249, 797)
    require(app.wait(timeout=6) == 0, 'Exit failed')
    print('Passed offline emergency stop and explicit Exit')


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
# Do not launch an actual browser or log a URL, even if the user's desktop has a default handler.
opener = home / 'xdg-open'
opener.write_text("""#!/bin/sh
if [ "$#" = 1 ] && [ "$1" = 'https://example.org/' ]; then
    printf ok >> "$HOME/browser-result"
else
    printf fail >> "$HOME/browser-result"
fi
""")
opener.chmod(0o700)
os.environ.update(PATH=str(home) + os.pathsep + os.environ['PATH'], BROWSER=str(opener))

with process(audio):
    wait(lambda: (home / 'pulse-test').exists(), 'Private PulseAudio server unavailable')
    require('isolated' in sp.check_output(['pactl', 'list', 'short', 'sinks'], text=True), 'Missing virtual sink')
    require(not window(main), 'Unexpected running instance')
    with process([os.environ['YR_NATIVE']]) as desktop:
        checks(desktop)
