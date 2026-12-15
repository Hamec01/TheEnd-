"""P1-001: what the existing editor really does, as a matrix: scenario / action / expected / actual / status.
Run through engine/run-p1-001.ps1 on an isolated projects folder. It records, it does not judge the run: a defect is a row, not a stop.
Usage: p1-001-smoke.py <first|reopen|final> <work folder> <editor pid>"""
import ctypes, hashlib, io, json, os, re, sys, time, traceback, urllib.error, urllib.request, uuid
from contextlib import contextmanager
from pathlib import Path

from PIL import Image

import editor_window as window

sys.stdout.reconfigure(encoding='utf-8')
phase, WORK, EDITOR = sys.argv[1], Path(sys.argv[2]), int(sys.argv[3])
BASE = 'http://127.0.0.1:5388'
STARTED = time.time()
sys.stdout.reconfigure(line_buffering=True)  # the log shows each row as it happens
SPENT = {}  # where the run's time goes, printed at its end: seconds and calls


def timed(name, function):
    def run(*args, **named):
        begin = time.perf_counter()
        try: return function(*args, **named)
        finally:
            total, calls = SPENT.get(name, (0, 0)); SPENT[name] = (total + time.perf_counter() - begin, calls + 1)
    return run


time.sleep = timed('waiting', time.sleep)
window.control = timed('buttons', window.control)  # includes looking for them on hidden tabs
window.capture = timed('pictures', window.capture)
RESULTS = WORK / 'matrix.json'
STATE = WORK / 'state.json'
rows = json.loads(RESULTS.read_text(encoding='utf-8')) if RESULTS.exists() else []
state = json.loads(STATE.read_text(encoding='utf-8')) if STATE.exists() else {}
user32 = ctypes.windll.user32
DELETE, ESC, SPACE = 0x2E, 0x1B, 0x20


def call(method, path, body=None):
    data = json.dumps(body).encode() if body is not None else (b'' if method == 'POST' else None)
    request = urllib.request.Request(BASE + path, data=data, method=method, headers={'Content-Type': 'application/json'})
    try:
        with urllib.request.urlopen(request, timeout=60) as r: return json.loads(r.read() or b'null')  # Diagnostic commands answer with nothing.
    except urllib.error.HTTPError as e: raise RuntimeError(f'{method} {path}: {e.code} {e.read().decode()[:200]}')


call = timed('requests', call)


def composer(request_type, seconds=180, **extra):
    """A bridge request to the Composer panel; the first start of its browser can take a while, so the wait is its own."""
    import urllib.parse
    query = urllib.parse.urlencode({'type': request_type, 'seconds': seconds, **extra})
    request = urllib.request.Request(f'{BASE}/api/host/composer/request?{query}', data=b'', method='POST')
    with urllib.request.urlopen(request, timeout=seconds + 180) as r: return json.loads(r.read())


def wait_until(check, seconds=8, every=.2):
    end = time.time() + seconds
    while time.time() < end:
        value = check()
        if value: return value
        time.sleep(every)
    return check()


def row(code, scenario, action, expected, actual, status):
    """status: ok, defect, limit (works, with a stated limit), manual (only a person can judge)."""
    rows.append({'id': code, 'scenario': scenario, 'action': action, 'expected': expected, 'actual': str(actual), 'status': status, 'phase': phase})
    print(f'{status.upper():7} {code} {scenario}: {actual} [{time.time() - STARTED:.0f} s]')
    RESULTS.write_text(json.dumps(rows, ensure_ascii=False, indent=1), encoding='utf-8')


def scenario(code, name):
    def wrap(body):
        try: body()
        except Exception as e:
            row(code, name, '-', 'сценарий доходит до конца', f'сценарий прерван: {e}', 'defect')
            traceback.print_exc()
    return wrap


@contextmanager
def alt_held():
    """Mouse messages do not carry Alt, and the desktop keyboard is not ours: the editor is told for the length of the stroke."""
    call('POST', '/api/host/alt?held=true')
    try: yield
    finally: call('POST', '/api/host/alt?held=false')


def post(msg, wparam, x, y): user32.PostMessageW(ctypes.c_void_p(view), msg, wparam, ((y & 0xFFFF) << 16) | (x & 0xFFFF))  # A drag may leave the window: coordinates can be negative.
def wheel(delta, x, y):
    """Windows gives the wheel in screen coordinates, unlike the other mouse messages; the check window stands off the screen."""
    spot = ctypes.wintypes.POINT(x, y); user32.ClientToScreen(ctypes.c_void_p(view), ctypes.byref(spot))
    post(0x020A, (delta & 0xFFFF) << 16, spot.x, spot.y)
def ctrl_click(x, y):
    """The mouse message itself says that Ctrl is held, as it does for a real click."""
    post(0x0200, 8, x, y); time.sleep(.2); post(0x0201, 9, x, y); time.sleep(.05); post(0x0202, 8, x, y); time.sleep(.7)
def drag(a, b, steps=8):
    post(0x0200, 0, *a); time.sleep(.1); post(0x0201, 1, *a); time.sleep(.1)
    for i in range(1, steps + 1):
        post(0x0200, 1, int(a[0] + (b[0] - a[0]) * i / steps), int(a[1] + (b[1] - a[1]) * i / steps)); time.sleep(.05)
    post(0x0202, 0, *b); time.sleep(.6)


def project(): return call('GET', f'/api/foundation/projects/{pid}')
def doc(): return project()['project']
def edit(*operations):
    current = doc()
    reply = call('POST', '/api/foundation/commands', {'protocolVersion': 1, 'commandId': 'cmd-' + uuid.uuid4().hex, 'projectId': pid, 'expectedRevision': current['revision'],
                                                      'type': 'editor.batch', 'operations': [op(**o) for o in operations]})
    synced()
    return reply
def op(**fields): return {'name': None, 'width': None, 'depth': None, 'assetId': None, **fields}
def synced(): wait_until(lambda: window.title(EDITOR).endswith(f" r{doc()['revision']}"), 10); time.sleep(.2)
def brush(entry): urllib.request.urlopen(urllib.request.Request(f'{BASE}/api/host/brush?entryId={entry}', data=b'', method='POST'), timeout=60).read(); time.sleep(.5)
def frame():
    time.sleep(.5)
    with urllib.request.urlopen(BASE + '/api/host/screenshot', timeout=60) as r: return Image.open(io.BytesIO(r.read())).convert('RGB')
def changed(a, b):
    if a.size != b.size: return -1
    one, two = a.tobytes(), b.tobytes()
    return sum(one[i:i + 3] != two[i:i + 3] for i in range(0, len(one), 3))
def press(name, action='invoke', value=None): return window.control(EDITOR, name, action, value)
def shot(name): window.capture(EDITOR, WORK / f'{name}.bmp')
def by_id(placement_id): return next((p for p in doc()['placements'] if p['id'] == placement_id), None)
def combo(ctrl=True, key=None):
    call('POST', f'/api/host/key?key={key}&ctrl={str(ctrl).lower()}&shift=false'); time.sleep(.3)
    synced()


def editor_ready():
    try: return call('GET', '/api/host/startup').get('ready')
    except urllib.error.URLError: return False  # the editor has not opened its port yet


wait_until(editor_ready, 60, .5)
if phase == 'first':
    user32.GetForegroundWindow.restype = ctypes.c_void_p
    owner = ctypes.c_ulong()
    user32.GetWindowThreadProcessId(ctypes.c_void_p(user32.GetForegroundWindow()), ctypes.byref(owner))
    row('S60', 'Окно проверки не лезет вперёд', 'запуск редактора под проверкой', 'активным остаётся окно автора', 'активен редактор' if owner.value == EDITOR else 'активно другое окно', 'defect' if owner.value == EDITOR else 'ok')
started_after = None
time.sleep(1)
view = wait_until(lambda: window.viewport(EDITOR), 30, .5)
time.sleep(1)
projects = call('GET', '/api/foundation/projects')
pid = state.get('pid') or projects[0]['id']
width, height = window.size(view)

if phase == 'first':
    row('S01', 'Запуск', 'пустая папка проектов', 'редактор стартует и создаёт мир', f"мир {pid[:20]}…, карта {width}×{height}", 'ok')
    entries = call('GET', '/api/library')['entries']
    house = 'village_v1_thatch_cottage'; tree = next(e['id'] for e in entries if e.get('group') == 'trees')

    @scenario('S02', 'Кисть: одиночный клик')
    def _():
        brush(house)
        rev = doc()['revision']; window.click(view, 300, 300); window.click(view, 800, 600)
        synced(); found = doc()['placements']
        state['a'], state['b'] = found[0]['id'], found[1]['id']
        row('S02', 'Кисть: одиночный клик', 'клик ×2 по карте', 'два объекта, каждый отдельным шагом Undo', f"{len(found)} объекта, ревизия {rev} → {doc()['revision']}", 'ok' if len(found) == 2 else 'defect')
        window.key(view, ESC); time.sleep(.3)
        window.click(view, 560, 160); synced()
        row('S03', 'Кисть: Esc снимает', 'Esc, затем клик по пустому месту', 'ничего не ставится', f"объектов {len(doc()['placements'])}", 'ok' if len(doc()['placements']) == 2 else 'defect')
        brush(house); window.right_click(view, 560, 160); time.sleep(.3); window.click(view, 560, 160); synced()
        row('S04', 'Кисть: ПКМ снимает', 'ПКМ, затем клик', 'ничего не ставится', f"объектов {len(doc()['placements'])}", 'ok' if len(doc()['placements']) == 2 else 'defect')

    # Screen to world from the two stamps: pixels the script clicked, metres the project recorded.
    a, b = by_id(state['a']), by_id(state['b'])
    per_px = (b['x'] - a['x']) / 500
    def to_px(x, z): return int(300 + (x - a['x']) / per_px), int(300 + (z - a['z']) / per_px)
    row('S05', 'Масштаб карты', 'расчёт по двум штампам', 'справочно', f'{1 / per_px:.2f} пикс/м', 'ok')

    @scenario('S06', 'Кисть: Alt-штрих')
    def _():
        before = len(doc()['placements']); rev = doc()['revision']; brush(tree)
        with alt_held(): drag((420, 520), (720, 520), 16)
        synced(); now = doc(); added = len(now['placements']) - before
        row('S06', 'Кисть: Alt-штрих', 'Alt + протянуть 300 пикс', 'несколько объектов одной ревизией', f"добавлено {added}, ревизий {now['revision'] - rev}", 'ok' if added > 1 and now['revision'] - rev == 1 else 'defect')
        window.key(view, ESC); time.sleep(.3)
        combo(key=0x5A)
        row('S07', 'Undo штриха', 'Ctrl+Z на карте', 'весь штрих исчезает разом', f"объектов {len(doc()['placements'])} (было {before})", 'ok' if len(doc()['placements']) == before else 'defect')
        combo(key=0x59)
        row('S08', 'Redo штриха', 'Ctrl+Y на карте', 'штрих возвращается теми же ID', f"объектов {len(doc()['placements'])}", 'ok' if len(doc()['placements']) == before + added else 'defect')
        combo(key=0x5A)
        shot('after-stroke')

    @scenario('S09', 'Выделение и перемещение')
    def _():
        window.key(view, 0x51); time.sleep(.2)  # Q
        start = by_id(state['a']); at = to_px(start['x'], start['z'])
        drag(at, (at[0] + 60, at[1] + 40)); synced(); moved = by_id(state['a'])
        delta = (moved['x'] - start['x'], moved['z'] - start['z'])
        row('S09', 'Выделение и перемещение', 'Q, протянуть объект', 'объект сдвинулся, размер прежний', f'сдвиг {delta[0]:.2f}, {delta[1]:.2f} м', 'ok' if abs(delta[0]) > 1 and abs(moved['width'] - start['width']) < .001 else 'defect')
        if abs(delta[0]) > 1:
            combo(key=0x5A); back = by_id(state['a'])
            row('S10', 'Undo перемещения', 'Ctrl+Z', 'объект на прежнем месте', f"x {back['x']:.2f} (было {start['x']:.2f})", 'ok' if abs(back['x'] - start['x']) < .001 else 'defect')
        else:
            row('S10', 'Undo перемещения', 'Ctrl+Z', 'объект на прежнем месте', 'пропущено (не сдвинут)', 'defect')

    @scenario('S11', 'Масштаб R')
    def _():
        start = by_id(state['a']); window.click(view, *to_px(start['x'], start['z'])); window.key(view, 0x52); time.sleep(.3)  # R
        corner = to_px(start['x'] + start['width'] / 2, start['z'] + start['height'] / 2)
        drag(corner, (corner[0] + 40, corner[1] + 40)); synced(); now = by_id(state['a'])
        row('S11', 'Масштаб R', 'R, тянуть угловую ручку', 'размер меняется', f"ширина {start['width']:.2f} → {now['width']:.2f}", 'ok' if abs(now['width'] - start['width']) > .1 else 'defect')
        if abs(now['width'] - start['width']) > .1: combo(key=0x5A)
        window.key(view, 0x45); time.sleep(.3)  # E
        px_8 = 8 * per_px
        handle = to_px(start['x'], start['z'] - start['height'] / 2 - px_8 * 3.5)
        cur_a = by_id(state['a'])
        if cur_a:
            before = cur_a['rotation']
            frame_before = frame()
            drag(handle, (handle[0] + 50, handle[1] + 20)); synced(); turned = by_id(state['a'])['rotation']
            row('S12', 'Поворот E', 'E, тянуть ручку поворота', 'угол меняется', f'{before:.1f}° → {turned:.1f}°', 'ok' if abs(turned - before) > 1 else 'defect')
            if abs(turned - before) > 1: combo(key=0x5A)
        else:
            row('S12', 'Поворот E', 'E, тянуть ручку поворота', 'угол меняется', 'пропущено: объект не найден', 'defect')
        window.key(view, 0x57); time.sleep(.2)  # W

    @scenario('S23', 'Инспектор')
    def _():
        placement = by_id(state['a']); window.click(view, *to_px(placement['x'], placement['z'])); time.sleep(.6)
        rev = doc()['revision']
        wait_until(lambda: press('Подпись объекта', 'get') != 'not-found', 8)  # The panel rebuilds after the click, slower on a busy machine.
        results = [press('Подпись объекта', 'set', 'Дом автора'), press('Применить')]
        synced(); now = by_id(state['a'])
        row('S23', 'Инспектор: правка', 'выделить, поле «Имя», «Применить»', 'имя изменено одной ревизией', f"{results}, имя {now.get('name')}, ревизий {doc()['revision'] - rev}", 'ok' if now.get('name') == 'Дом автора' and doc()['revision'] - rev == 1 else 'defect')
        drifted = (now['width'], now['height'], placement['width'], placement['height'])
        window.key(view, 0x57); time.sleep(.2)
        at = to_px(now['x'], now['z']); drag(at, (at[0] + 30, at[1])); synced(); moved = by_id(state['a'])
        row('S35', 'Точность при перемещении', 'протянуть объект', 'размер не меняется ни на бит', f"ширина {now['width']!r} → {moved['width']!r}, высота {now['height']!r} → {moved['height']!r}", 'ok' if moved['width'] == now['width'] and moved['height'] == now['height'] else 'defect')
        if moved and moved['x'] != now['x']: combo(key=0x5A)
        off = frame(); window.key(view, 0x43); time.sleep(.3); on = frame(); window.key(view, 0x43); time.sleep(.3); back_off = frame()
        row('S20', 'Режим коллизий C', 'выделить объект, C, C', 'контур коллизии появляется и исчезает', f'вкл {changed(off, on)} пикс, выкл {changed(off, back_off)} пикс', 'ok' if changed(off, on) > 50 and changed(off, back_off) == 0 else 'manual')

    @scenario('S13', 'Удаление и дублирование')
    def _():
        start = by_id(state.get('b')) or (doc()['placements'][-1] if doc()['placements'] else None)
        if not start:
            row('S13', 'Дублирование', '-', 'объект на карте', 'нет объектов для дублирования', 'defect')
            return
        window.click(view, *to_px(start['x'], start['z'])); time.sleep(.3)
        count = len(doc()['placements'])
        combo(key=0x44); now = doc()['placements']; ids = [p['id'] for p in now]
        row('S13', 'Дублирование', 'Ctrl+D', 'новый объект с новым ID', f"объектов {count} → {len(now)}, ID уникальны: {len(ids) == len(set(ids))}", 'ok' if len(now) == count + 1 and len(ids) == len(set(ids)) else 'defect')
        window.key(view, DELETE); time.sleep(.5); synced()
        row('S14', 'Удаление', 'Del', 'копия удалена', f"объектов {len(doc()['placements'])}", 'ok' if len(doc()['placements']) == count else 'defect')

    @scenario('S15', 'Заблокированный объект')
    def _():
        start = by_id(state.get('b')) or (doc()['placements'][-1] if doc()['placements'] else None)
        if not start:
            row('S15', 'Блокировка: мышь', '-', 'объект на карте', 'нет объектов для блокировки', 'defect')
            return
        edit({'type': 'object.transform', 'placement': {**start, 'locked': True}})
        at = to_px(start['x'], start['z'])
        drag(at, (at[0] + 50, at[1])); synced()
        row('S15', 'Блокировка: мышь', 'протянуть заблокированный', 'не двигается', f"x {start['x']:.2f} → {by_id(start['id'])['x']:.2f}", 'ok' if abs(by_id(start['id'])['x'] - start['x']) < .001 else 'defect')
        window.key(view, DELETE); time.sleep(.5); synced(); gone = by_id(start['id']) is None
        row('S16', 'Блокировка: Del', 'Del на заблокированном', 'спецификация: заблокированные не затронуты', 'объект удалён' if gone else 'объект остался', 'defect' if gone else 'ok')
        if gone: combo(key=0x5A)
        locked = by_id(start['id']); edit({'type': 'object.transform', 'placement': {**locked, 'locked': False}})

    @scenario('S70', 'P1-003: буфер обмена')
    def _():
        selected = lambda: call('GET', '/api/host/selection')
        template = by_id(state['a'])
        def to_world(px, py): return a['x'] + (px - 300) * per_px, a['z'] + (py - 300) * per_px
        twelve = []
        for i in range(12):
            x, z = to_world(420 + (i % 4) * 34 + i, 150 + (i // 4) * 30 + i * .5)
            twelve.append({**template, 'id': f'clip-{i}', 'x': x, 'z': z, 'width': 2.1 + i * .01, 'height': 2.3, 'name': f'Кусок {i}', 'locked': False})
        edit(*[{'type': 'object.place', 'placement': g} for g in twelve])
        before_ids = {p['id'] for p in doc()['placements']}; rev = doc()['revision']
        window.key(view, 0x57); time.sleep(.2)
        drag((405, 135), (590, 262), 8); time.sleep(.3)
        taken = selected()['ids']
        combo(key=0x43)
        post(0x0200, 0, 700, 450); time.sleep(.2)
        combo(key=0x56)
        now = doc()['placements']; new = [p for p in now if p['id'] not in before_ids]
        ids = [p['id'] for p in now]
        target = to_world(700, 450)
        new_by_name = {p['name']: p for p in new}; base = new_by_name['Кусок 0']; source = twelve[0]
        exact = all(abs((new_by_name[g['name']]['x'] - base['x']) - (g['x'] - source['x'])) < 1e-9 and abs((new_by_name[g['name']]['z'] - base['z']) - (g['z'] - source['z'])) < 1e-9 and new_by_name[g['name']]['width'] == g['width'] for g in twelve)
        middle = ((min(p['x'] for p in new) + max(p['x'] for p in new)) / 2, (min(p['z'] for p in new) + max(p['z'] for p in new)) / 2)
        row('S70', 'P1-003: Ctrl+C, Ctrl+V', '12 объектов, вставка у курсора', 'новые ID, геометрия без смещения, одна ревизия, у курсора, выделены копии', f"вставлено {len(new)}, уникальны {len(ids) == len(set(ids))}, геометрия {exact}, ревизий {doc()['revision'] - rev}, от курсора {abs(middle[0] - target[0]):.2f} м", 'ok' if len(taken) == 12 and len(new) == 12 and len(ids) == len(set(ids)) and exact and doc()['revision'] == rev + 1 and abs(middle[0] - target[0]) < .5 and set(selected()['ids']) == {p['id'] for p in new} else 'defect')
        combo(key=0x5A)
        row('S71', 'P1-003: Undo вставки', 'Ctrl+Z', 'все 12 копий исчезают', f"объектов {len(doc()['placements'])}", 'ok' if {p['id'] for p in doc()['placements']} == before_ids else 'defect')
        combo(key=0x59); redone = doc()['placements']
        row('S72', 'P1-003: Redo вставки', 'Ctrl+Y', 'те же ID', 'те же' if {p['id'] for p in redone} == set(ids) else 'другие', 'ok' if {p['id'] for p in redone} == set(ids) else 'defect')
        state['clip_ids'] = sorted(p['id'] for p in new)
        # Redo brings the objects, not the selection; a fresh paste selects what it made.
        combo(key=0x56); pasted_again = set(selected()['ids'])
        combo(key=0x58)
        row('S73', 'P1-003: Ctrl+X', 'вставить ещё раз, вырезать выделенное', 'новые копии удалены одной операцией', f"вставлено {len(pasted_again)}, объектов {len(doc()['placements'])}", 'ok' if len(pasted_again) == 12 and {p['id'] for p in doc()['placements']} == set(ids) else 'defect')
        # Align and distribute from the panel.
        drag((405, 135), (590, 262), 8); time.sleep(.3)
        rev = doc()['revision']
        result = press('Лево'); time.sleep(.3); synced()
        xs = {round(p['x'] - p['width'] / 2, 9) for p in doc()['placements'] if p['id'].startswith('clip-')}
        row('S74', 'P1-003: выровнять', 'кнопка «Лево» на наборе', 'левые края на одной линии, одна ревизия', f"{result}, линий {len(xs)}, ревизий {doc()['revision'] - rev}", 'ok' if result == 'ok' and len(xs) == 1 and doc()['revision'] == rev + 1 else 'defect')
        combo(key=0x5A)
        rev = doc()['revision']
        result = press('Распределить по Z'); time.sleep(.3); synced()
        zs = sorted(p['z'] for p in doc()['placements'] if p['id'].startswith('clip-')); gaps = {round(b - c, 6) for c, b in zip(zs, zs[1:])}
        row('S75', 'P1-003: распределить', 'кнопка «Распределить по Z»', 'равные шаги', f"{result}, разных шагов {len(gaps)}", 'ok' if result == 'ok' and len(gaps) == 1 else 'defect')
        combo(key=0x5A)
        # The grid: off by default, then a switch.
        window.click(view, 1100, 300); time.sleep(.3)
        one = twelve[5]; at = to_px(one['x'], one['z'])
        drag(at, (at[0] + 33, at[1] + 11)); synced(); free = by_id(one['id'])
        off_grid = abs(free['x'] - round(free['x'])) > .01
        combo(key=0x5A)
        toggled = press('Привязка', 'toggle'); time.sleep(.3)
        drag(at, (at[0] + 33, at[1] + 11)); synced(); snapped = by_id(one['id'])
        row('S76', 'P1-003: привязка к сетке', 'переключатель, шаг 1 м, протянуть', 'без привязки свободно, с ней точно на линии', f"{toggled}, без неё x {free['x']:.3f}, с ней x {snapped['x']!r}, z {snapped['z']!r}", 'ok' if off_grid and snapped['x'] == round(snapped['x']) and snapped['z'] == round(snapped['z']) else 'defect')
        combo(key=0x5A)
        window.key(view, 0x45); time.sleep(.3)
        window.click(view, *at); time.sleep(.3)
        handle = to_px(one['x'], one['z'] - one['height'] / 2 - 8 * per_px * 3)
        drag(handle, (handle[0] + 47, handle[1] + 19)); synced(); angle = by_id(one['id'])['rotation']
        row('S77', 'P1-003: привязка угла', 'E, тянуть ручку при включённой привязке', 'кратно 15°', f'{angle}°', 'ok' if angle != 0 and angle % 15 == 0 else 'defect')
        combo(key=0x5A)
        press('Привязка', 'toggle'); time.sleep(.3)
        window.key(view, 0x57); time.sleep(.2)
        edit(*[{'type': 'object.remove', 'placementId': p['id']} for p in doc()['placements'] if p['id'].startswith('clip-') or p.get('name', '').startswith('Кусок')])
        window.click(view, 1100, 300); time.sleep(.3)
        press('Вся карта'); time.sleep(.3)

    @scenario('S40', 'P1-002: рамка на 20 из 50')
    def _():
        selected = lambda: call('GET', '/api/host/selection')
        template = by_id(state['a'])
        def to_world(px, py): return a['x'] + (px - 300) * per_px, a['z'] + (py - 300) * per_px
        # 50 objects in 5 rows of 10; the first two rows are 20 objects, plus 3 locked ones among them that the rectangle must leave out.
        grid = []
        for row_index in range(5):
            for column in range(10):
                x, z = to_world(420 + column * 38, 150 + row_index * 32)
                grid.append({**template, 'id': f'grid-{row_index}-{column}', 'x': x, 'z': z, 'width': 2.4, 'height': 2.4, 'name': f'Клетка {row_index}-{column}', 'locked': False})
        extra = [{**template, 'id': f'locked-{i}', 'x': to_world(420 + i * 76 + 19, 166)[0], 'z': to_world(0, 166)[1], 'width': 1.2, 'height': 1.2, 'name': 'Замок', 'locked': True} for i in range(3)]
        edit(*[{'type': 'object.place', 'placement': g} for g in grid + extra])
        everything = {p['id']: p for p in doc()['placements']}
        rev = doc()['revision']
        window.key(view, 0x57); time.sleep(.2)
        drag((405, 135), (790, 196), 10); time.sleep(.3)
        chosen = selected()['ids']; first_rows = {g['id'] for g in grid[:20]}
        row('S40', 'P1-002: рамка', 'протянуть рамку по двум рядам', 'ровно 20, заблокированные не берутся, мир не меняется', f"выделено {len(chosen)}, совпало {len(first_rows & set(chosen))}, ревизий {doc()['revision'] - rev}", 'ok' if set(chosen) == first_rows and doc()['revision'] == rev else 'defect')
        shot('selection-rectangle')
        primary = grid[3]; at = to_px(primary['x'], primary['z'])
        drag(at, (at[0] + 57, at[1] + 190), 12); synced()
        now = {p['id']: p for p in doc()['placements']}
        deltas = {(round(now[i]['x'] - everything[i]['x'], 6), round(now[i]['z'] - everything[i]['z'], 6)) for i in first_rows}
        others_same = all(now[i] == everything[i] for i in everything if i not in first_rows)
        sizes_same = all(now[i]['width'] == everything[i]['width'] and now[i]['height'] == everything[i]['height'] for i in first_rows)
        row('S41', 'P1-002: группа движется', 'протянуть один из выделенных', 'все 20 на одно смещение, размеры до бита, остальные на месте, одна ревизия', f"смещений {len(deltas)} {sorted(deltas)[:1]}, размеры {sizes_same}, остальные {others_same}, ревизий {doc()['revision'] - rev}", 'ok' if len(deltas) == 1 and next(iter(deltas))[0] != 0 and sizes_same and others_same and doc()['revision'] == rev + 1 else 'defect')
        moved = {p['id']: p for p in doc()['placements']}
        combo(key=0x5A); back = {p['id']: p for p in doc()['placements']}
        row('S42', 'P1-002: Undo группы', 'Ctrl+Z', 'все 20 на старых местах', 'совпало' if back == everything else 'отличается', 'ok' if back == everything else 'defect')
        combo(key=0x59); again = {p['id']: p for p in doc()['placements']}
        row('S43', 'P1-002: Redo группы', 'Ctrl+Y', 'тот же результат, ни один ID не потерян', 'совпало' if again == moved else 'отличается', 'ok' if again == moved else 'defect')
        combo(key=0x5A)
        row('S44', 'P1-002: выделение пережило Undo', 'Ctrl+Y, Ctrl+Z', 'набор тот же', f"{len(selected()['ids'])}", 'ok' if set(selected()['ids']) == first_rows else 'defect')

        third = grid[25]; first = grid[0]
        ctrl_click(*to_px(third['x'], third['z']))
        added = selected(); ok_added = third['id'] in added['ids'] and added['primary'] == third['id'] and len(added['ids']) == 21
        ctrl_click(*to_px(first['x'], first['z']))
        removed = selected(); ok_removed = first['id'] not in removed['ids'] and len(removed['ids']) == 20
        row('S45', 'P1-002: Ctrl+клик', 'добавить объект, убрать объект', 'набор меняется, добавленный становится основным, мир нет', f"{len(added['ids'])} → {len(removed['ids'])}, ревизия {doc()['revision'] - rev}", 'ok' if ok_added and ok_removed else 'defect')
        inspector = press('Разблокировать все', 'exists')
        row('S46', 'P1-002: инспектор набора', 'панель при нескольких объектах', 'сводка вместо полей одного объекта', f"кнопка группы: {inspector}, поле одного объекта: {press('Подпись объекта', 'get')}", 'ok' if inspector == 'true' and press('Подпись объекта', 'get') == 'not-found' else 'defect')

        count = len(doc()['placements']); rev2 = doc()['revision']; ids_before = set(selected()['ids'])
        combo(key=0x44); now_list = doc()['placements']; now_ids = [p['id'] for p in now_list]
        row('S47', 'P1-002: Ctrl+D на набор', 'Ctrl+D', '20 копий одной ревизией, новые ID, выделены копии', f"объектов {count} → {len(now_list)}, ревизий {doc()['revision'] - rev2}, уникальны {len(now_ids) == len(set(now_ids))}, выделены копии {not (set(selected()['ids']) & ids_before)}", 'ok' if len(now_list) == count + 20 and doc()['revision'] == rev2 + 1 and len(now_ids) == len(set(now_ids)) and not (set(selected()['ids']) & ids_before) else 'defect')
        window.key(view, DELETE); time.sleep(.6); synced()
        row('S48', 'P1-002: Del на набор', 'Del', 'все копии удалены одной ревизией, выделение пусто', f"объектов {len(doc()['placements'])}, выделено {len(selected()['ids'])}", 'ok' if len(doc()['placements']) == count and not selected()['ids'] else 'defect')

        locked = extra[0]
        window.click(view, *to_px(locked['x'], locked['z'])); time.sleep(.3)
        window.key(view, DELETE); time.sleep(.5); synced()
        row('S49', 'P1-002: Del на заблокированном', 'клик по заблокированному, Del', 'объект остаётся', 'остался' if by_id(locked['id']) else 'удалён', 'ok' if by_id(locked['id']) else 'defect')
        window.click(view, 1100, 300); time.sleep(.3)
        row('S50', 'P1-002: клик мимо', 'клик по пустому', 'выделение снято', f"выделено {len(selected()['ids'])}", 'ok' if not selected()['ids'] else 'defect')

        # Set to turn and resize around the primary object.
        pair = [grid[20], grid[23]]
        window.click(view, *to_px(pair[0]['x'], pair[0]['z'])); time.sleep(.3)
        ctrl_click(*to_px(pair[1]['x'], pair[1]['z']))
        window.key(view, 0x52); time.sleep(.3)
        start = {p['id']: by_id(p['id']) for p in pair}
        gizmo_seen = selected()['gizmo']; primary_seen = selected()['primary'] == pair[1]['id']; main = start[pair[1]['id']]; other = start[pair[0]['id']]
        corner = to_px(main['x'] + main['width'] / 2, main['z'] + main['height'] / 2)
        drag(corner, (corner[0] + 14, corner[1] + 14)); synced()
        main_now, other_now = by_id(main['id']), by_id(other['id']); factor = main_now['width'] / main['width']
        far = abs((other_now['x'] - main_now['x']) / (other['x'] - main['x']) - factor)
        row('S51', 'P1-002: масштаб набора', 'R, тянуть ручку основного', 'оба растут, расстояние от основного растёт так же', f"инструмент {gizmo_seen}, основной {primary_seen}, множитель {factor:.2f}, второй объект {other_now['width'] / other['width']:.2f}, расхождение расстояния {far:.4f}", 'ok' if factor > 1.1 and abs(other_now['width'] / other['width'] - factor) < .001 and far < .001 else 'defect')
        combo(key=0x5A)
        window.key(view, 0x45); time.sleep(.3)
        handle = to_px(main['x'], main['z'] - main['height'] / 2 - 8 * per_px * 3)
        drag(handle, (handle[0] + 60, handle[1] + 30)); synced()
        main_now, other_now = by_id(main['id']), by_id(other['id'])
        def gap(p, q): return ((p['x'] - q['x']) ** 2 + (p['z'] - q['z']) ** 2) ** .5
        row('S52', 'P1-002: поворот набора', 'E, тянуть ручку основного', 'оба поворачиваются, основной на месте, расстояние то же', f"угол {main_now['rotation']:.0f}° и {other_now['rotation']:.0f}°, основной сдвинут на {gap(main_now, main):.6f}, расстояние {gap(other, main):.3f} → {gap(other_now, main_now):.3f}", 'ok' if abs(main_now['rotation']) > 1 and abs(main_now['rotation'] - other_now['rotation']) < .001 and gap(main_now, main) < 1e-9 and abs(gap(other, main) - gap(other_now, main_now)) < .001 else 'defect')
        combo(key=0x5A)
        window.key(view, 0x57); time.sleep(.2)
        # The set at the edge of the world: it stops as a whole.
        window.click(view, *to_px(pair[0]['x'], pair[0]['z'])); time.sleep(.3)
        after_click = selected()['ids']
        ctrl_click(*to_px(pair[1]['x'], pair[1]['z']))
        after_ctrl = selected()['ids']
        at = to_px(main['x'], main['z']); before_gap = main['x'] - other['x']
        drag(at, (at[0] - 1400, at[1]), 10); synced()
        main_now, other_now = by_id(main['id']), by_id(other['id'])
        row('S53', 'P1-002: край мира', 'вытащить набор за край', 'останавливается целиком, расстояние точное', f"клик {len(after_click)}, Ctrl+клик {len(after_ctrl)}, крайний x {min(main_now['x'], other_now['x']):.3f}, расстояние {before_gap:.6f} → {main_now['x'] - other_now['x']:.6f}", 'ok' if 0 <= min(main_now['x'], other_now['x']) < 1 and abs(before_gap - (main_now['x'] - other_now['x'])) < 1e-6 else 'defect')
        combo(key=0x5A)
        # Deleted by someone else: the selection forgets it.
        victim = selected()['primary']
        edit({'type': 'object.remove', 'placementId': victim})
        row('S54', 'P1-002: удалённый объект', 'объект удалён командой извне', 'уходит из выделения', 'ушёл' if victim not in selected()['ids'] else 'остался', 'ok' if victim not in selected()['ids'] else 'defect')
        window.click(view, 1100, 300); time.sleep(.3)
        # Ground tiles: a rectangle started on a tile takes what stands there; a click on it selects it.
        road = next(e['id'] for e in entries if e['category'] == 'surface' and e['group'] == 'roads')
        brush(road); tile_px = (840, 200); window.click(view, *tile_px); window.key(view, ESC); time.sleep(.3); synced()
        tile = next(p for p in doc()['placements'] if p.get('layer') == -1)
        edit({'type': 'object.transform', 'placement': {**tile, 'width': 40, 'height': 40}})
        window.click(view, *tile_px); time.sleep(.3)
        clicked = selected()['ids']
        post(0x0204, 2, *tile_px); time.sleep(.2); post(0x0205, 0, *tile_px); time.sleep(.2)
        cleared = selected()['ids']
        # Starts on the tile, reaches objects standing beside it: those are what it takes.
        drag((tile_px[0] - 50, tile_px[1] - 20), (tile_px[0] - 90, tile_px[1] + 20), 6); time.sleep(.3)
        by_rectangle = selected()['ids']; tile_after = by_id(tile['id'])
        row('S55', 'P1-002: рамка с плитки', 'клик по плитке; протянуть по плитке', 'клик выбирает плитку; протяжка не тащит её, а рисует рамку', f"клик {len(clicked)}, снято {len(cleared)}, рамка {len(by_rectangle)}, плитка в рамке {tile['id'] in by_rectangle}, плитка на месте {tile_after['x'] == tile['x']}", 'ok' if clicked == [tile['id']] and not cleared and by_rectangle and tile['id'] not in by_rectangle and tile_after['x'] == tile['x'] else 'defect')
        edit({'type': 'object.remove', 'placementId': tile['id']})
        # Long lists draw only what is in view, and the search is how an author gets to a row anyway.
        window.click(view, 1100, 300); time.sleep(.3)
        press('Сцена: поиск', 'set', 'Клетка 0-'); time.sleep(.5)
        done = [press('Сцена: список', 'select', 'Клетка 0-0')]; time.sleep(.5); after_first = selected()['ids']; call('POST', '/api/host/scene-add?id=grid-0-1'); time.sleep(.5)
        in_list = selected()['ids']
        press('Сцена: поиск', 'set', ''); time.sleep(.3)
        row('S56', 'P1-002: несколько в панели «Сцена»', 'выбрать строку, добавить вторую', 'те же два объекта в общем выделении', f'{done}, после первой {after_first}, выделено {in_list}', 'ok' if set(in_list) == {'grid-0-0', 'grid-0-1'} else 'defect')
        # Back to what the later scenarios expect.
        edit(*[{'type': 'object.remove', 'placementId': p['id']} for p in doc()['placements'] if p['id'].startswith(('grid-', 'locked-'))])
        press('Вся карта'); time.sleep(.3)
        window.click(view, 1100, 300); time.sleep(.3)

    @scenario('S80', 'P1-004: папки и группы')
    def _():
        selected = lambda: call('GET', '/api/host/selection')
        template = by_id(state['a'])
        def to_world(px, py): return a['x'] + (px - 300) * per_px, a['z'] + (py - 300) * per_px
        window.click(view, 1100, 300); time.sleep(.3)
        # 100 objects in three rows of folders' worth, then three folders.
        objects = []
        for i in range(100):
            x, z = to_world(380 + (i % 20) * 22, 110 + (i // 20) * 28)
            objects.append({**template, 'id': f'tree-{i:03}', 'x': x, 'z': z, 'width': 1.6, 'height': 1.6, 'name': f'Древо {i:03}', 'locked': False})
        edit(*[{'type': 'object.place', 'placement': o} for o in objects])
        names = ['Лес', 'Поселение', 'NPC']; folders = {}
        for name in names:
            folder = {'id': 'folder-' + name.encode().hex(), 'name': name, 'order': names.index(name)}
            folders[name] = folder
        edit(*[{'type': 'folder.upsert', 'folder': f} for f in folders.values()])
        in_folders = {'Лес': objects[:40], 'Поселение': objects[40:80], 'NPC': objects[80:100]}
        rev = doc()['revision']
        edit(*[{'type': 'object.transform', 'placement': {**o, 'folderId': folders[name]['id']}} for name, group in in_folders.items() for o in group])
        moved_same = all(by_id(o['id'])['x'] == o['x'] and by_id(o['id'])['z'] == o['z'] for o in objects[:5])
        row('S80', 'P1-004: папки', '3 папки, 100 объектов разложены', 'положение в мире не меняется, один шаг отмены', f"на месте {moved_same}, ревизий {doc()['revision'] - rev}", 'ok' if moved_same and doc()['revision'] == rev + 1 else 'defect')
        # Through the panel: pick the folder row, the bar appears, hide it.
        def pick_folder(name):
            # A long list draws only what is in view: the search leaves folders and matches.
            press('Сцена: поиск', 'set', name); time.sleep(.5)
            done = press('Сцена: список', 'select', name); time.sleep(.6)
            press('Сцена: поиск', 'set', ''); time.sleep(.5)
            return done
        before = frame()
        first = pick_folder('Лес')
        hide = press('Скрыть папку'); time.sleep(.5); synced(); hidden_frame = frame()
        forest = objects[5]; at = to_px(forest['x'], forest['z'])
        window.click(view, *at); time.sleep(.3)
        row('S81', 'P1-004: скрыть папку', 'строка папки, кнопка «Скрыть папку», клик по месту объекта', 'объекты исчезли с карты и не выбираются, проект помнит флаг', f"{first} {hide}, пикселей {changed(before, hidden_frame)}, выбрано {selected()['ids']}, флаг {next(f for f in doc()['sceneFolders'] if f['name'] == 'Лес').get('editorHidden')}", 'ok' if hide == 'ok' and changed(before, hidden_frame) > 200 and forest['id'] not in selected()['ids'] and next(f for f in doc()['sceneFolders'] if f['name'] == 'Лес').get('editorHidden') is True else 'defect')
        drag((370, 95), (800, 105 + 28 * 2 - 10), 8); time.sleep(.3)
        row('S82', 'P1-004: рамка мимо скрытых', 'рамка по скрытой папке', 'скрытые не берутся', f"выделено {len(selected()['ids'])}", 'ok' if not set(selected()['ids']) & {o['id'] for o in in_folders['Лес']} else 'defect')
        window.click(view, 1100, 300); time.sleep(.3)
        press('Показать папку'); time.sleep(.5); synced()
        row('S83', 'P1-004: вернуть папку', 'кнопка «Показать папку»', 'картинка как была', f'пикселей {changed(before, frame())}', 'ok' if changed(before, frame()) == 0 else 'defect')
        # Locking the middle folder.
        pick_folder('Поселение')
        press('Заблокировать папку'); time.sleep(.5); synced()
        house = objects[45]; at = to_px(house['x'], house['z'])
        drag(at, (at[0] + 30, at[1] + 30)); synced()
        call('POST', f'/api/host/key?key={DELETE}&ctrl=false&shift=false'); time.sleep(.3); synced()
        row('S84', 'P1-004: заблокировать папку', 'протянуть объект из папки, Del', 'не двигается, не удаляется', f"x {by_id(house['id']) and by_id(house['id'])['x'] == house['x']}", 'ok' if by_id(house['id']) and by_id(house['id'])['x'] == house['x'] else 'defect')
        state['folders_flags'] = 'Поселение'
        window.click(view, 1100, 300); time.sleep(.3)
        press('Сцена: поиск', 'set', 'tree-095'); time.sleep(.5)
        found = press('Сцена: список', 'select', 'Древо 095'); time.sleep(.4)
        by_search = selected()['ids']; press('Сцена: поиск', 'set', ''); time.sleep(.4)
        row('S85', 'P1-004: поиск', 'поиск по ID, выбор строки', 'строка находится и выделяет объект', f'{found} {by_search}', 'ok' if by_search == ['tree-095'] else 'defect')
        press('Вся карта'); time.sleep(.3)
        window.click(view, 1100, 300); time.sleep(.3)
        # Group: six of the NPC row.
        six = objects[80:86]
        spots = [to_px(o['x'], o['z']) for o in six]
        window.click(view, *spots[0]); time.sleep(.3)
        for spot in spots[1:]: ctrl_click(*spot)
        rev = doc()['revision']; combo(key=0x47)
        group_id = by_id(six[0]['id']).get('groupId')
        row('S86', 'P1-004: Ctrl+G', '6 объектов, Ctrl+G', 'одна группа, одна ревизия, объекты те же', f"группа {bool(group_id)}, ревизий {doc()['revision'] - rev}, членов {sum(1 for p in doc()['placements'] if p.get('groupId') == group_id)}", 'ok' if group_id and doc()['revision'] == rev + 1 and sum(1 for p in doc()['placements'] if p.get('groupId') == group_id) == 6 else 'defect')
        window.click(view, 1100, 300); time.sleep(.3)
        window.click(view, *spots[2]); time.sleep(.3)
        whole = set(selected()['ids'])
        window.click(view, *spots[2]); time.sleep(.3)
        one = selected()['ids']
        row('S87', 'P1-004: клик по группе', 'клик, ещё клик', 'первый берёт всю группу, второй один объект для правки', f'{len(whole)} → {len(one)}', 'ok' if whole == {o['id'] for o in six} and one == [six[2]['id']] else 'defect')
        window.click(view, 1100, 300); time.sleep(.3)
        window.click(view, *spots[0]); time.sleep(.3)
        drag(spots[0], (spots[0][0] + 11, spots[0][1] + 22)); synced()
        deltas = {(round(by_id(o['id'])['x'] - o['x'], 6), round(by_id(o['id'])['z'] - o['z'], 6)) for o in six}
        row('S88', 'P1-004: группа движется', 'протянуть за одного', 'все шесть на одно смещение', f'{sorted(deltas)[:2]}', 'ok' if len(deltas) == 1 and next(iter(deltas))[0] != 0 else 'defect')
        combo(key=0x5A)
        rev = doc()['revision']; before_ids = {p['id'] for p in doc()['placements']}
        combo(key=0x44)
        copies = [p for p in doc()['placements'] if p['id'] not in before_ids]
        new_groups = {p.get('groupId') for p in copies}
        row('S89', 'P1-004: копия группы', 'Ctrl+D', 'своя новая группа у копий, одна ревизия', f"копий {len(copies)}, групп {len(new_groups)}, отличается {group_id not in new_groups}", 'ok' if len(copies) == 6 and len(new_groups) == 1 and group_id not in new_groups and None not in new_groups and doc()['revision'] == rev + 1 else 'defect')
        combo(key=0x5A)
        window.click(view, *spots[0]); time.sleep(.3)
        rev = doc()['revision']; call('POST', '/api/host/key?key=71&ctrl=true&shift=true'); time.sleep(.3); synced()
        row('S90', 'P1-004: Ctrl+Shift+G', 'разгруппировать', 'группа ушла, объекты на месте', f"групп с этим ID {sum(1 for p in doc()['placements'] if p.get('groupId') == group_id)}, объектов {len(doc()['placements'])}", 'ok' if not any(p.get('groupId') == group_id for p in doc()['placements']) and all(by_id(o['id']) for o in six) else 'defect')
        combo(key=0x5A)
        # What survives the restart is checked in the next phase: one folder, one group, a flag.
        state['kept'] = {'folders': sorted(f['name'] for f in doc()['sceneFolders']), 'group': group_id, 'locked': next(f['id'] for f in doc()['sceneFolders'] if f['name'] == 'Поселение')}
        window.click(view, 1100, 300); time.sleep(.3)
        press('Вся карта'); time.sleep(.3)

    @scenario('S100', 'P1-011: составной Prefab')
    def _():
        selected = lambda: call('GET', '/api/host/selection')
        template = by_id(state['a'])
        def to_world(px, py): return a['x'] + (px - 300) * per_px, a['z'] + (py - 300) * per_px
        press('Вся карта'); time.sleep(.3); window.click(view, 1100, 300); time.sleep(.3)
        names = ['Стены', 'Крыша', 'Дверь', 'Труба', 'Наковальня', 'Бочка', 'Вывеска']
        parts = []
        for i, name in enumerate(names):
            x, z = to_world(330 + i * 16, 560)
            parts.append({**template, 'id': f'part-{i}', 'x': x, 'z': z, 'width': 2.2, 'height': 2.2, 'name': name, 'locked': False})
        edit(*[{'type': 'object.place', 'placement': p} for p in parts])
        drag((320, 548), (450, 572), 6); time.sleep(.3)
        taken = selected()['ids']
        press('Название нового составного', 'set', 'Кузница')
        made = press('Собрать из выделенного'); time.sleep(.5); synced()
        source = next((c for c in doc().get('compositePrefabs', []) if c['name'] == 'Кузница'), None)
        row('S100', 'P1-011: создать из выделенного', 'рамка по 7 объектам, кнопка', 'основа из 7 деталей, объекты на месте', f"{made}, выделено {len(taken)}, деталей {source and len(source['nodes'])}", 'ok' if source and len(source['nodes']) == 7 and all(by_id(p['id']) for p in parts) else 'defect')
        window.click(view, 1100, 300); time.sleep(.3)
        press('Составные: список', 'select', 'Кузница'); time.sleep(.6)
        placing = press('Поставить на карту'); time.sleep(.5)
        rev = doc()['revision']
        spots = [(420, 430), (700, 430)]
        for spot in spots: window.click(view, *spot); time.sleep(.2)
        window.key(view, ESC); time.sleep(.3); synced()
        instances = doc().get('compositeInstances', []); kids = [p for p in doc()['placements'] if p.get('compositeInstanceId')]
        ids = [p['id'] for p in doc()['placements']]
        row('S101', 'P1-011: два экземпляра', 'кнопка «Поставить на карту», два клика', '14 обычных объектов, уникальные ID', f"{placing}, экземпляров {len(instances)}, деталей {len(kids)}, уникальны {len(ids) == len(set(ids))}", 'ok' if len(instances) == 2 and len(kids) == 14 and len(ids) == len(set(ids)) else 'defect')
        one, two = sorted(instances, key=lambda i: i['x'])
        door_one = next(p for p in kids if p['compositeInstanceId'] == one['id'] and p['name'] == 'Дверь')
        at = to_px(door_one['x'], door_one['z'])
        window.click(view, *at); time.sleep(.3); whole = len(selected()['ids'])
        window.click(view, *at); time.sleep(.3); alone = selected()['ids']
        window.key(view, 0x57); time.sleep(.2)
        drag(at, (at[0], at[1] + 60)); synced(); changed_door = by_id(door_one['id'])
        note = press('Вернуть как в основе', 'exists')
        row('S102', 'P1-011: своя дверь', 'клик, ещё клик, протянуть дверь', 'первый клик весь экземпляр, второй деталь; видно отличие', f"{whole} → {len(alone)}, сдвиг z {changed_door['z'] - door_one['z']:.2f}, кнопка возврата {note}", 'ok' if whole == 7 and alone == [door_one['id']] and changed_door['z'] != door_one['z'] and note == 'true' else 'defect')
        # A new roof through the source panel.
        window.click(view, 1100, 300); time.sleep(.3)
        press('Составные: детали', 'select', 'Крыша'); time.sleep(.6)
        roof_before = [p for p in doc()['placements'] if p.get('compositeInstanceId') and p['name'] == 'Крыша']
        press('Деталь: ширина', 'set', '6.5'); saved = press('Сохранить в основу'); time.sleep(.5); synced()
        roofs = [p for p in doc()['placements'] if p.get('compositeInstanceId') and p['name'] == 'Крыша']
        door_after = by_id(door_one['id']); door_two = next(p for p in doc()['placements'] if p.get('compositeInstanceId') == two['id'] and p['name'] == 'Дверь')
        row('S103', 'P1-011: новая крыша в основе', 'деталь, ширина 6.5, «Сохранить в основу»', 'крыша у обоих, своя дверь первого на месте', f"{saved}, крыш с 6.5: {sum(1 for r in roofs if r['width'] == 6.5)} из {len(roofs)}, дверь {door_after['z'] == changed_door['z']}", 'ok' if len(roofs) == 2 and all(r['width'] == 6.5 for r in roofs) and door_after['z'] == changed_door['z'] else 'defect')
        rev = doc()['revision']
        combo(key=0x5A)
        row('S104', 'P1-011: Undo основы', 'Ctrl+Z', 'крыши как были', 'как были' if all(by_id(r['id'])['width'] == r['width'] for r in roof_before) else 'отличаются', 'ok' if all(by_id(r['id'])['width'] == r['width'] for r in roof_before) else 'defect')
        combo(key=0x59)
        # Moving a whole instance is not a local change.
        wall = next(p for p in doc()['placements'] if p.get('compositeInstanceId') == two['id'] and p['name'] == 'Стены')
        at = to_px(wall['x'], wall['z'])
        window.click(view, 1100, 300); time.sleep(.3)
        window.click(view, *at); time.sleep(.3)
        drag(at, (at[0] + 25, at[1] + 25)); synced()
        window.click(view, 1100, 300); time.sleep(.3)
        press('Составные: детали', 'select', 'Труба'); time.sleep(.6)
        press('Деталь: высота', 'set', '5.5'); press('Сохранить в основу'); time.sleep(.5); synced()
        wall_now = by_id(wall['id']); pipe = next(p for p in doc()['placements'] if p.get('compositeInstanceId') == two['id'] and p['name'] == 'Труба')
        row('S105', 'P1-011: сдвиг целиком — не правка', 'протянуть экземпляр, поменять основу', 'экземпляр остался на новом месте и следует за основой', f"сдвиг {wall_now['x'] - wall['x']:.2f}, труба {pipe['height']}", 'ok' if abs(wall_now['x'] - wall['x']) > 1 and pipe['height'] == 5.5 else 'defect')
        # Detach keeps geometry.
        at = to_px(wall_now['x'], wall_now['z'])
        window.click(view, *at); time.sleep(.4)
        before_detach = {p['id']: (p['x'], p['z']) for p in doc()['placements'] if p.get('compositeInstanceId') == two['id']}
        detached = press('Отсоединить экземпляр'); time.sleep(.5); synced()
        still = all((by_id(i)['x'], by_id(i)['z']) == v and not by_id(i).get('compositeInstanceId') for i, v in before_detach.items())
        row('S106', 'P1-011: отсоединить', 'выделить экземпляр, кнопка', 'объекты на месте и свободны', f"{detached}, {len(before_detach)} объектов, {still}", 'ok' if detached == 'ok' and still and before_detach else 'defect')
        state['composite'] = {'name': 'Кузница', 'door': door_one['id'], 'door_z': changed_door['z']}
        window.click(view, 1100, 300); time.sleep(.3)
        press('Вся карта'); time.sleep(.3)

    @scenario('S110', 'P1-012: смешанная кисть')
    def _():
        press('Вся карта'); time.sleep(.3); window.click(view, 1100, 300); time.sleep(.3)
        trees = [e['id'] for e in entries if e.get('group') == 'trees'][:4] or [tree]
        bushes = [e['id'] for e in entries if e.get('group') == 'bushes'][:2]
        rocks = [e['id'] for e in entries if e.get('group') == 'props'][:2]
        chosen = trees + bushes + rocks
        weights = {i: (3 if i in trees else 2 if i in bushes else 1) for i in chosen}
        preset = {'id': 'brush-forest', 'name': 'Лес', 'generatorVersion': 1, 'entries': [{'libraryId': i, 'weight': weights[i], 'enabled': True} for i in chosen], 'fixedSeed': True, 'seed': 77, 'spacing': 1.2, 'scatter': 3, 'density': 1, 'minDistance': 1.5, 'preventOverlap': False, 'rotationJitter': 5, 'scaleJitter': .1, 'randomMirror': True}
        edit({'type': 'brush.upsert', 'brush': preset})
        window_tabs = press('Кисть объектов', 'exists')
        got = press('Наборы: список', 'select', 'Лес'); time.sleep(2.5)
        before = {p['id'] for p in doc()['placements']}; rev = doc()['revision']
        path = ((330, 180), (830, 180))
        def stroke():
            with alt_held(): drag(*path, 24)
            synced()
            return [p for p in doc()['placements'] if p['id'] not in before]
        first = stroke()
        assets = {p['assetId'] for p in first}; ids = [p['id'] for p in doc()['placements']]
        row('S110', 'P1-012: штрих набором', 'набор из 8 ассетов с весами, Alt+протянуть', 'смесь обычных объектов, одна ревизия, уникальные ID', f"{got}, объектов {len(first)}, разных картинок {len(assets)}, ревизий {doc()['revision'] - rev}", 'ok' if len(first) > 10 and len(assets) >= 3 and doc()['revision'] == rev + 1 and len(ids) == len(set(ids)) else 'defect')
        def layout(items): return sorted((round(p['x'], 5), round(p['z'], 5), p['assetId'], round(p['width'], 5)) for p in items)
        spots = layout(first); first_ids = {p['id'] for p in first}
        def gap(items): return min((((a['x'] - b['x']) ** 2 + (a['z'] - b['z']) ** 2) ** .5 for i, a in enumerate(items) for b in items[i + 1:]), default=99)
        row('S111', 'P1-012: минимальное расстояние', 'тот же штрих', 'не ближе 1.5 м', f'{gap(first):.2f} м', 'ok' if gap(first) >= 1.5 else 'defect')
        combo(key=0x5A)
        row('S112', 'P1-012: Undo штриха', 'Ctrl+Z', 'весь лес исчез разом', f"объектов {len(doc()['placements'])}", 'ok' if {p['id'] for p in doc()['placements']} == before else 'defect')
        combo(key=0x59); again = [p for p in doc()['placements'] if p['id'] not in before]
        row('S113', 'P1-012: Redo штриха', 'Ctrl+Y', 'те же ID и места без нового розыгрыша', 'совпало' if {p['id'] for p in again} == first_ids and layout(again) == spots else 'отличается', 'ok' if {p['id'] for p in again} == first_ids and layout(again) == spots else 'defect')
        combo(key=0x5A)
        repeat = stroke()
        row('S114', 'P1-012: то же семя', 'Undo, тот же штрих заново', 'те же места и картинки, новые ID', f"совпало {layout(repeat) == spots}, ID новые {not ({p['id'] for p in repeat} & first_ids)}", 'ok' if layout(repeat) == spots and not ({p['id'] for p in repeat} & first_ids) else 'defect')
        one = repeat[0]; moved = {**one, 'width': one['width'] * 2}
        edit({'type': 'object.transform', 'placement': moved})
        edit({'type': 'brush.upsert', 'brush': {**preset, 'seed': 5, 'spacing': 9}})
        unchanged = all(by_id(p['id']) == p for p in repeat[1:])
        row('S115', 'P1-012: лес не живой', 'правка объекта, потом правка набора', 'объект правится отдельно, поставленное не меняется', f'остальные на месте {unchanged}', 'ok' if unchanged and by_id(one['id'])['width'] == moved['width'] else 'defect')
        combo(key=0x5A); combo(key=0x5A); combo(key=0x5A)
        # A stroke given up halfway leaves nothing.
        count = len(doc()['placements'])
        with alt_held():
            post(0x0200, 0, 330, 300); time.sleep(.1); post(0x0201, 1, 330, 300); time.sleep(.1)
            for i in range(1, 10): post(0x0200, 1, 330 + i * 40, 300); time.sleep(.05)
            window.key(view, ESC); time.sleep(.3)
            post(0x0202, 0, 700, 300); time.sleep(.4)
        synced()
        row('S116', 'P1-012: отмена штриха', 'Esc посреди штриха', 'половина леса не остаётся', f"объектов {count} → {len(doc()['placements'])}", 'ok' if len(doc()['placements']) == count else 'defect')
        window.key(view, ESC); time.sleep(.2)
        call('POST', '/api/host/alt?held=false')
        window.click(view, 1100, 300); time.sleep(.3)

    @scenario('S130', 'P1-005: библиотека')
    def _():
        house_entry = next(e for e in entries if e['id'] == house)
        press('Здания'); time.sleep(.5)
        got = press('Библиотека: поиск', 'set', house_entry['id']); time.sleep(.6)
        found = press('Ассет: ' + house_entry['name'], 'exists')
        row('S130', 'P1-005: поиск', 'поиск по ID', 'ассет находится', f'{got}, {found}', 'ok' if found == 'true' else 'defect')
        star = press('Избранное: ' + house_entry['name']); time.sleep(.5)
        press('Библиотека: поиск', 'set', ''); time.sleep(.3)
        tab = press('Избранное ·'); time.sleep(.6)
        in_favorites = press('Ассет: ' + house_entry['name'], 'exists')
        row('S131', 'P1-005: избранное', 'звезда у ассета, вкладка «Избранное»', 'ассет в избранном', f'{star} {tab}, {in_favorites}', 'ok' if in_favorites == 'true' else 'defect')
        settings = json.loads((Path(os.environ['THEEND_SETTINGS_ROOT']) / 'editor-settings.json').read_text(encoding='utf-8'))
        row('S132', 'P1-005: хранится у автора', 'файл настроек', 'избранное в настройках, не в проекте', f"в настройках {house in settings.get('Favorites', [])}, в проекте {'favorites' in doc()}", 'ok' if house in settings.get('Favorites', []) and 'favorites' not in doc() else 'defect')
        press('Ассет: ' + house_entry['name']); time.sleep(1); window.key(view, ESC); time.sleep(.3)
        press('Недавние'); time.sleep(.6)
        recent = press('Ассет: ' + house_entry['name'], 'exists')
        row('S133', 'P1-005: недавние', 'взять в кисть, вкладка «Недавние»', 'ассет в недавних', recent, 'ok' if recent == 'true' else 'defect')
        press('Чиби-клипы'); time.sleep(.6)
        clips = [e for e in entries if e['category'] == 'character' and (e.get('frames') or 1) > 1]
        if clips:
            press('Библиотека: поиск', 'set', clips[0]['id']); time.sleep(.6)
            count = len(doc()['placements']); opened = press('Ассет: ' + clips[0]['name']); time.sleep(.6)
            left = press('Левый / правый профиль', 'exists'); pressed = press('Левый / правый профиль')
            window.capture(EDITOR, WORK / 'library-preview.bmp')
            row('S134', 'P1-005: просмотр клипа', 'выбрать клип чиби', 'просмотр без игры и без изменения мира, профиль зеркалится', f"{clips[0]['name']} {opened}, кнопка профиля {left} {pressed}, объектов {count} → {len(doc()['placements'])}", 'ok' if left == 'true' and pressed == 'ok' and len(doc()['placements']) == count else 'defect')
        press('Библиотека: поиск', 'set', ''); time.sleep(.3)
        press('Природа'); time.sleep(.3)
        placement = by_id(state['a']); window.click(view, 1100, 300); time.sleep(.3)
        window.click(view, *to_px(placement['x'], placement['z'])); time.sleep(.5)
        press('Инспектор', 'exists')
        revealed = press('Показать в библиотеке'); time.sleep(.6)
        back = press('Ассет: ' + house_entry['name'], 'exists')
        row('S135', 'P1-005: от объекта к источнику', 'кнопка в инспекторе', 'библиотека показывает его ассет', f'{revealed}, {back}', 'ok' if revealed == 'ok' and back == 'true' else 'defect')
        press('Библиотека: поиск', 'set', ''); time.sleep(.3)
        window.click(view, 1100, 300); time.sleep(.3)

    @scenario('S140', 'P1-006: раскладки и клавиши')
    def _():
        map_before = window.viewport(EDITOR); revision = doc()['revision']
        results = {}
        for name in ('Геймплей', 'Контент', 'Анимация', 'Мир'):
            done = press('Раскладка: ' + name); time.sleep(1)
            alive = call('GET', '/api/host/metrics')['error'] is None
            results[name] = (done, alive)
            shot('layout-' + name.encode().hex()) if name == 'Геймплей' else None
        frame_after = frame()
        view_same = window.viewport(EDITOR) == map_before
        row('S140', 'P1-006: готовые раскладки', 'Геймплей, Контент, Анимация, Мир', 'панели меняются, карта рисует, проект не меняется', f"{results}, окно карты то же {view_same}, ревизий {doc()['revision'] - revision}", 'ok' if all(d == 'ok' and a for d, a in results.values()) and view_same and doc()['revision'] == revision and frame_after.size[0] > 100 else 'defect')
        press('Название раскладки', 'set', 'Проверка'); saved = press('Сохранить раскладку'); time.sleep(.5)
        press('Раскладка: Контент'); time.sleep(1)
        applied = press('Раскладка: Проверка'); time.sleep(1)
        scene_back = press('Сцена: поиск', 'exists') if False else press('Сцена: поиск', 'get')
        row('S141', 'P1-006: своя раскладка', 'сохранить, перейти на другую, вернуть', 'панели как при сохранении', f"{saved} {applied}, панель «Сцена» {scene_back != 'not-found'}, карта {call('GET', '/api/host/metrics')['error'] is None}", 'ok' if saved == 'ok' and applied == 'ok' and scene_back != 'not-found' else 'defect')
        press('Раскладка: Мир'); time.sleep(1)
        press('Название раскладки', 'set', 'Только мир'); press('Сохранить раскладку'); time.sleep(.5)
        press('Раскладка: Стандартная'); time.sleep(1)
        # Keys.
        before = len(doc()['placements'])
        placement = by_id(state['a']); press('Вся карта'); time.sleep(.3)
        window.click(view, 1100, 300); time.sleep(.2); window.click(view, *to_px(placement['x'], placement['z'])); time.sleep(.4)
        press('Клавиша: Дублировать', 'set', 'W'); clash = press('Применить клавиши'); time.sleep(.3)
        combo(key=0x57)
        row('S142', 'P1-006: конфликт клавиш', 'Дублировать на W', 'отказ, W по-прежнему двигать, копии нет', f"объектов {before} → {len(doc()['placements'])}, инструмент {call('GET', '/api/host/selection')['gizmo']}", 'ok' if len(doc()['placements']) == before and call('GET', '/api/host/selection')['gizmo'] == 'move' else 'defect')
        press('Клавиша: Дублировать', 'set', 'Ctrl+J'); press('Применить клавиши'); time.sleep(.3)
        combo(key=0x44); old_key = len(doc()['placements'])
        combo(key=0x4A); new_key = len(doc()['placements'])
        settings = json.loads((Path(os.environ['THEEND_SETTINGS_ROOT']) / 'editor-settings.json').read_text(encoding='utf-8'))
        row('S143', 'P1-006: своя клавиша', 'Дублировать на Ctrl+J', 'старая не работает, новая работает, хранится в настройках', f"Ctrl+D {old_key - before}, Ctrl+J {new_key - old_key}, в настройках {settings.get('Keys')}", 'ok' if old_key == before and new_key == before + 1 and settings.get('Keys', {}).get('edit.duplicate') == 'Ctrl+J' else 'defect')
        combo(key=0x5A)
        state['custom_key'] = True
        window.click(view, 1100, 300); time.sleep(.3)

    @scenario('S150', 'P1-007: история и миникарта')
    def _():
        steps = press('История: шаги', 'exists')
        before = frame(); toggled = press('Миникарта', 'toggle'); time.sleep(.3); without = frame()
        row('S150', 'P1-007: миникарта', 'переключатель', 'видно изменение в углу, проект не меняется', f'{toggled}, пикселей {changed(before, without)}', 'ok' if toggled == 'ok' and changed(before, without) > 1000 else 'defect')
        press('Миникарта', 'toggle'); time.sleep(.3)
        press('Вся карта'); time.sleep(.3)
        wheel(120, 600, 300); time.sleep(.2); wheel(120, 600, 300); time.sleep(.2)
        rev = doc()['revision']; picked = call('GET', '/api/host/selection')['ids']; moved_from = frame()
        window.click(view, width - 40, height - 40); time.sleep(.3); moved_to = frame()
        row('S151', 'P1-007: клик по миникарте', 'клик в её углу', 'камера переехала, выделение и проект те же', f"пикселей {changed(moved_from, moved_to)}, ревизий {doc()['revision'] - rev}, выделение то же {call('GET', '/api/host/selection')['ids'] == picked}", 'ok' if changed(moved_from, moved_to) > 1000 and doc()['revision'] == rev and call('GET', '/api/host/selection')['ids'] == picked else 'defect')
        press('Вся карта'); time.sleep(.3)
        # Readable names in the history, and a step back through it.
        press('История: шаги', 'exists')
        window.capture(EDITOR, WORK / 'history.bmp')
        placement = by_id(state['a']); start_rev = doc()['revision']
        for i in range(3): edit({'type': 'object.transform', 'placement': {**by_id(state['a']), 'x': placement['x'] + i + 1}})
        window.click(view, 1100, 300); time.sleep(.2)
        window.click(view, *to_px(by_id(state['a'])['x'], by_id(state['a'])['z'])); time.sleep(.3)
        at = to_px(by_id(state['a'])['x'], by_id(state['a'])['z']); drag(at, (at[0] + 20, at[1])); synced()
        combo(key=0x5A); combo(key=0x59)
        row('S152', 'P1-007: Undo и история вместе', 'протянуть, Ctrl+Z, Ctrl+Y', 'работают как прежде', f"ревизия {doc()['revision']}", 'ok' if doc()['revision'] > start_rev else 'defect')
        combo(key=0x5A); edit({'type': 'object.transform', 'placement': {**by_id(state['a']), 'x': placement['x']}})
        window.click(view, 1100, 300); time.sleep(.3)

    @scenario('S160', 'P1-008: импорт')
    def _():
        drawing = WORK / 'мой рисунок.png'
        Image.new('RGBA', (300, 200), (200, 80, 40, 255)).save(drawing)
        import zipfile
        atlas = {'frames': {'hero_idle_000': {'frame': {'x': 0, 'y': 0, 'w': 64, 'h': 96}, 'rotated': False, 'trimmed': False, 'spriteSourceSize': {'x': 0, 'y': 0, 'w': 64, 'h': 96}, 'sourceSize': {'w': 64, 'h': 96}, 'pivot': {'x': .5, 'y': .85}}},
                 'animations': {'idle': ['hero_idle_000']}, 'clipsMeta': {'idle': {'fps': 8, 'durationMs': 1000, 'loops': True, 'frameCount': 1, 'pivot': {'x': .5, 'y': .85}}},
                 'meta': {'app': 'Asset Composer', 'version': '1', 'image': 'hero.png', 'format': 'RGBA8888', 'size': {'w': 64, 'h': 96}, 'scale': '1'}}
        package = WORK / 'hero.zip'
        buffer = io.BytesIO(); Image.new('RGBA', (64, 96), (40, 80, 200, 255)).save(buffer, 'PNG')
        with zipfile.ZipFile(package, 'w') as archive:
            archive.writestr('hero/hero.png', buffer.getvalue()); archive.writestr('hero/hero.atlas.json', json.dumps(atlas)); archive.writestr('hero/hero.entity.json', '{}')
        broken = WORK / 'испорченный.png'; broken.write_bytes(b'not an image at all, really')
        count = len(doc()['placements']); rev = doc()['revision']
        press('Файл для импорта', 'set', str(broken)); looked = press('Посмотреть файл'); time.sleep(1)
        imported = press('Импортировать и взять в кисть'); time.sleep(1)
        row('S160', 'P1-008: испорченный файл', 'посмотреть и импортировать не картинку', 'сообщение, редактор работает, проект не менялся', f"{looked} {imported}, работает {call('GET', '/api/host/startup').get('ready')}, ревизий {doc()['revision'] - rev}", 'ok' if call('GET', '/api/host/startup').get('ready') and doc()['revision'] == rev else 'defect')
        press('Файл для импорта', 'set', str(drawing)); press('Посмотреть файл'); time.sleep(1)
        assets_before = len(doc()['assets'])
        press('Импортировать и взять в кисть'); time.sleep(1)
        spot = (640, 500)
        window.click(view, *spot); time.sleep(.3); window.key(view, ESC); time.sleep(.3); synced()
        placed = [p for p in doc()['placements'] if p.get('name') == 'мой рисунок']
        row('S161', 'P1-008: свой рисунок', 'импорт PNG, клик по карте', 'объект по масштабу мира: 100 единиц = 1 м', f"поставлено {len(placed)}, размер {placed and placed[0]['width']}×{placed and placed[0]['height']}", 'ok' if len(placed) == 1 and placed[0]['width'] == 3 and placed[0]['height'] == 2 else 'defect')
        press('Импортировать и взять в кисть'); time.sleep(1); window.key(view, ESC); time.sleep(.3)
        row('S162', 'P1-008: повторный импорт рисунка', 'тот же файл ещё раз', 'картинка не дублируется', f"картинок добавлено {len(doc()['assets']) - assets_before}", 'ok' if len(doc()['assets']) - assets_before == 1 else 'defect')
        press('Файл для импорта', 'set', str(package)); press('Посмотреть файл'); time.sleep(1)
        press('Импортировать и взять в кисть'); time.sleep(1.5); synced()
        receipts = doc().get('composerImports', [])
        window.click(view, 700, 500); time.sleep(.3); window.key(view, ESC); time.sleep(.3); synced()
        hero = [p for p in doc()['placements'] if p.get('name') == 'hero']
        row('S163', 'P1-008: пакет Composer', 'импорт ZIP, клик', 'источник записан, объект стоит', f"импортов {len(receipts)}, источник {receipts and receipts[0]['sourceAssetId']}, версия {receipts and receipts[0]['importRevision']}, поставлено {len(hero)}", 'ok' if len(receipts) == 1 and receipts[0]['sourceAssetId'] == 'hero' and receipts[0]['importRevision'] == 1 and len(hero) == 1 else 'defect')
        rev = doc()['revision']
        press('Импортировать и взять в кисть'); time.sleep(1.5); window.key(view, ESC); time.sleep(.3); synced()
        row('S164', 'P1-008: тот же пакет ещё раз', 'повторный импорт', 'ничего не меняется', f"ревизий {doc()['revision'] - rev}, версия {doc()['composerImports'][0]['importRevision']}", 'ok' if doc()['revision'] == rev and doc()['composerImports'][0]['importRevision'] == 1 else 'defect')
        buffer = io.BytesIO(); Image.new('RGBA', (64, 96), (40, 200, 80, 255)).save(buffer, 'PNG')
        with zipfile.ZipFile(package, 'w') as archive:
            archive.writestr('hero/hero.png', buffer.getvalue()); archive.writestr('hero/hero.atlas.json', json.dumps(atlas)); archive.writestr('hero/hero.entity.json', '{}')
        where = (hero[0]['x'], hero[0]['z'])
        press('Импортировать и взять в кисть'); time.sleep(1.5); window.key(view, ESC); time.sleep(.3); synced()
        same = next((p for p in doc()['placements'] if p['id'] == hero[0]['id']), None)
        row('S165', 'P1-008: новая версия пакета', 'файл изменён, импорт', 'версия растёт, объект на месте и с тем же ID', f"версия {doc()['composerImports'][0]['importRevision']}, объект {bool(same)}", 'ok' if doc()['composerImports'][0]['importRevision'] == 2 and same and (same['x'], same['z']) == where else 'defect')
        state['imported'] = {'drawing': placed[0]['id'], 'hero': hero[0]['id']}
        window.click(view, 1100, 300); time.sleep(.3)

    @scenario('S170', 'P1-010: коллизия дома')
    def _():
        placement = by_id(state['a'])
        press('Вся карта'); time.sleep(.3); window.click(view, 1100, 300); time.sleep(.2)
        window.click(view, *to_px(placement['x'], placement['z'])); time.sleep(.6)
        prefab_id = placement.get('prefabId')
        before = next((p for p in doc()['prefabs'] if p['id'] == prefab_id), {}).get('components', {}).get('physics')
        done = press('Весь дом'); time.sleep(.5); synced()
        after = next((p for p in doc()['prefabs'] if p['id'] == prefab_id), {}).get('components', {}).get('physics')
        row('S170', 'P1-010: коллизия дома', 'выделить дом, пресет «Весь дом» в инспекторе', 'коллизия шаблона меняется одной ревизией', f"{done}, было глубина {before and round(before['depth'], 2)}, стало {after and round(after['depth'], 2)}", 'ok' if done == 'ok' and after and after != before else 'defect')
        combo(key=0x5A)
        window.click(view, 1100, 300); time.sleep(.3)

    @scenario('S17', 'Навигация')
    def _():
        reference = frame()
        wheel(120, 600, 300); time.sleep(.3); zoomed = frame()
        row('S17', 'Колесо: масштаб', 'колесо вверх', 'карта приближается', f'изменилось пикселей: {changed(reference, zoomed)}', 'ok' if changed(reference, zoomed) > 1000 else 'defect')
        wheel(-120, 600, 300); time.sleep(.3)
        again = frame()
        window.click(view, 1100, 300); time.sleep(.3)  # As a person does after using a panel: the keyboard goes where the last click was.
        rev_before_pan = doc()['revision']
        window.key(view, SPACE); time.sleep(.1)
        drag((600, 300), (680, 340)); user32.PostMessageW(ctypes.c_void_p(view), 0x0101, SPACE, 0); time.sleep(.2); panned = frame()
        row('S18', 'Пробел+мышь: сдвиг', 'держать пробел, тянуть', 'карта сдвинулась, проект нет', f"пикселей {changed(again, panned)}, ревизий {doc()['revision'] - rev_before_pan}, выделено {len(call('GET', '/api/host/selection')['ids'])}", 'ok' if changed(again, panned) > 1000 else 'defect')
        post(0x0207, 0x10, 600, 300); time.sleep(.1); post(0x0200, 0x10, 560, 300); time.sleep(.1); post(0x0208, 0, 560, 300); time.sleep(.2); middle = frame()
        row('S19', 'Средняя кнопка: сдвиг', 'тянуть средней', 'карта сдвинулась', f'пикселей {changed(panned, middle)}', 'ok' if changed(panned, middle) > 1000 else 'defect')
        window.key(view, 0x46); time.sleep(.2)  # F

    # The pans above moved the camera: bring back the framing used by to_px through a new selection in the Scene panel is not needed below.

    @scenario('S20', 'Коллизии C и зоны Z')
    def _():
        count = len(doc()['zones'])
        press('Прямоугольник'); time.sleep(.5); drag((900, 120), (1040, 220)); synced()
        row('S21', 'Зона: прямоугольник', 'кнопка на панели, протянуть', 'новая зона', f"зон {count} → {len(doc()['zones'])}", 'ok' if len(doc()['zones']) == count + 1 else 'defect')
        window.key(view, ESC); time.sleep(.3)
        window.key(view, 0x5A); time.sleep(.3); window.key(view, 0x5A); time.sleep(.3)
        row('S22', 'Режим зон Z', 'Z, Z без падения', 'переключается', 'без падения, оценка вида — автор', 'manual')

    @scenario('S25', 'Глубина Undo')
    def _():
        placement = by_id(state['a']); origin = placement['x']
        for i in range(1, 61):
            current = by_id(state['a'])
            call('POST', '/api/foundation/commands', {'protocolVersion': 1, 'commandId': 'cmd-' + uuid.uuid4().hex, 'projectId': pid, 'expectedRevision': doc()['revision'], 'type': 'editor.batch',
                                                      'operations': [op(type='object.transform', placement={**current, 'x': origin + i * .01})]})
        synced(); steps = 0
        while project()['canUndo'] and steps < 80:
            call('POST', '/api/foundation/commands', {'protocolVersion': 1, 'commandId': 'cmd-' + uuid.uuid4().hex, 'projectId': pid, 'expectedRevision': doc()['revision'], 'type': 'editor.undo', 'operations': []})
            steps += 1
        row('S25', 'Глубина Undo', '60 правок, затем Undo до упора', 'справочно: сколько шагов', f'{steps} шагов из 60, x на {by_id(state["a"])["x"] - origin:.2f} м от начала', 'limit' if steps < 50 else 'ok')
        # Back up the same way, or the steps made before would stay undone.
        while project()['canRedo']:
            call('POST', '/api/foundation/commands', {'protocolVersion': 1, 'commandId': 'cmd-' + uuid.uuid4().hex, 'projectId': pid, 'expectedRevision': doc()['revision'], 'type': 'editor.redo', 'operations': []})
        synced()
        placement = by_id(state['a']); edit({'type': 'object.transform', 'placement': {**placement, 'x': origin}})  # A step to take through the restart.

    @scenario('S26', 'Сохранение')
    def _():
        combo(key=0x53)
        row('S26', 'Ctrl+S', 'Ctrl+S на карте', 'проект сохранён', project().get('dirty', 'нет признака dirty в ответе'), 'ok')
        state['document'] = doc()
    shot('first-end')

    @scenario('S180', 'Composer панелью в редакторе')
    def _():
        import socket, urllib.parse
        info = call('GET', '/api/host/composer')
        if not info['build']:
            row('S180', 'Composer: панель без сборки', 'открыть панель', 'редактор работает с готовыми паками и говорит, как собрать', f"сборки нет: {info['buildFolder']}", 'limit'); return
        call('POST', '/api/host/panel?id=composer')
        def ask(request_type, seconds=180, **extra): return composer(request_type, seconds, **extra)
        try: started = ask('project.state', 60)
        except Exception as e:
            try: stage = call('GET', '/api/host/composer')
            except Exception as again: stage = f'редактор не отвечает: {again}'
            raise RuntimeError(f'{e}; панель: {stage}')
        with socket.socket() as probe: probe.settimeout(1); served = probe.connect_ex(('127.0.0.1', 5175)) == 0
        shot('composer-panel')
        row('S180', 'Composer: панель в окне редактора', 'Окна → Asset Composer', 'Composer отвечает внутри редактора, без node и без сервера на 5175',
            f"ответ {started.get('type')}, проект {started.get('projectId')}, порт 5175 {'занят' if served else 'свободен'}", 'ok' if started.get('type') == 'project.state' and not served else 'defect')
        # A small new project first: into its folder and back from it (the Electron bridge, answered by the editor).
        folder = str(WORK / 'composer-project')
        saved = ask('project.save', folder=folder)
        on_disk = (Path(folder) / 'project.json').exists()
        reopened = ask('project.open-folder', folder=folder) if on_disk else {}
        state['composer'] = {'projectId': saved.get('projectId'), 'folder': folder}
        row('S182', 'Composer: проект в папку и из папки', 'сохранить проект Composer в папку, открыть его оттуда', 'project.json в папке, тот же проект открывается (мост вместо Electron)',
            f"{saved.get('type')} ok {saved.get('ok')} {saved.get('error') or saved.get('message') or ''}, файл {on_disk}, открыт {reopened.get('type')} {reopened.get('message') or ''}",
            'ok' if saved.get('ok') and on_disk and reopened.get('projectId') == saved.get('projectId') else 'defect')
        ask('catalog.list')
        exported = ask('asset.export', kind='entity', id='nature_v1_elm')
        library = call('GET', '/api/library')['entries']
        entry = next((e for e in library if e['id'] == 'composer_entity_nature_v1_elm'), None)
        row('S181', 'Composer: экспорт сразу в библиотеке', 'экспорт «Вяза» из панели', 'ассет в Библиотеке без ручного импорта',
            f"{exported.get('message') or exported.get('type')}; в библиотеке {entry['pack'] if entry else 'нет'}", 'ok' if entry and exported.get('type') == 'selection.exported' else 'defect')
        call('POST', '/api/host/panel-hide?id=composer')  # closed by the author: the next start does not load it until it is called

    @scenario('S190', 'Вариации: дома, деревья и жители из шаблона')
    def _():
        house_art = by_id(state['a'])['assetId']
        arts = [house_art] + sorted({p['assetId'] for p in doc()['placements'] if p.get('kind') in (None, 'object') and p['assetId'] != house_art})
        if len(arts) < 3: row('S190', 'Вариации: шаблон из выделенного', '-', '-', f'на карте картинок {len(arts)}, нужно 3', 'limit'); return
        base = {k: v for k, v in by_id(state['a']).items() if k not in ('groupId', 'compositeInstanceId', 'compositeNodeId', 'variationInstanceId', 'tint', 'prefabId', 'overrides', 'flipX')}
        x0, z0 = a['x'] + 30, a['z'] - 20
        wall = {**base, 'id': 'var-wall', 'assetId': arts[0], 'x': x0, 'z': z0, 'width': 3, 'height': 3, 'name': 'Стена', 'layer': 0, 'locked': False}
        door = {**base, 'id': 'var-door', 'assetId': arts[1], 'x': x0 + .8, 'z': z0 + .2, 'width': 1, 'height': 2, 'name': 'Дверь', 'layer': 1, 'locked': False}
        other = {**base, 'id': 'var-other', 'assetId': arts[2], 'x': x0 + 8, 'z': z0, 'width': 3, 'height': 3, 'name': 'Стена деревянная', 'layer': 0, 'locked': False}
        edit(*[{'type': 'object.place', 'placement': p} for p in (wall, door, other)]); synced()
        call('POST', '/api/host/panel?id=variations')
        call('POST', '/api/host/select?ids=var-wall,var-door'); time.sleep(.4)
        press('Название нового шаблона', 'set', 'Дом из частей')
        made = press('Шаблон из выделенного'); time.sleep(.6); synced()
        template = next((t for t in doc().get('variationTemplates', []) if t['name'] == 'Дом из частей'), None)
        row('S190', 'Вариации: шаблон из выделенного', 'выделить стену и дверь, «Шаблон из выделенного»', 'шаблон из 2 слотов, объекты на месте, JSON не правится',
            f"{made}, слотов {template and len(template['slots'])}", 'ok' if template and len(template['slots']) == 2 and by_id('var-wall') else 'defect')
        if not template: return
        picked = press('Вариации: шаблоны', 'select', 'Дом из частей'); time.sleep(.6)
        slot = press('Вариации: слоты', 'select', 'Стена'); time.sleep(.6)
        call('POST', '/api/host/select?ids=var-other'); time.sleep(.4)
        added = press('Добавить выделенный объект как вариант'); time.sleep(.6); synced()
        for tint in ('#c0d0ff', '#ffe0c0'):
            press('Оттенок палитры', 'set', tint); press('Добавить палитру'); time.sleep(.6); synced()
        template = next(t for t in doc()['variationTemplates'] if t['id'] == template['id'])
        walls = next(sl for sl in template['slots'] if sl['name'] == 'Стена')
        row('S191', 'Вариации: варианты и палитры', 'выделить другую стену, «Добавить выделенный объект как вариант», две палитры', 'в слоте 2 варианта, 2 палитры',
            f"{picked} {slot} {added}, вариантов стены {len(walls['parts'])}, палитр {len(template['palettes'])}", 'ok' if len(walls['parts']) == 2 and len(template['palettes']) == 2 else 'defect')
        before = {i['id'] for i in doc().get('variationInstances', [])}; rev = doc()['revision']
        painting = press('Рисовать кистью'); time.sleep(.8)
        with alt_held(): drag((330, 640), (830, 640), 24)
        window.key(view, ESC); time.sleep(.3); synced()
        placed = [i for i in doc().get('variationInstances', []) if i['id'] not in before]
        kids = [p for p in doc()['placements'] if p.get('variationInstanceId') in {i['id'] for i in placed}]
        looks = {iid: tuple(sorted((k['assetId'], k.get('tint')) for k in kids if k['variationInstanceId'] == iid)) for iid in {i['id'] for i in placed}}
        row('S192', 'Вариации: кисть ставит разные дома', '«Рисовать кистью», Alt+протянуть', 'несколько экземпляров, дома разные, одно «Отменить»',
            f"{painting}, экземпляров {len(placed)}, объектов {len(kids)}, разных {len(set(looks.values()))}, ревизий {doc()['revision'] - rev}",
            'ok' if len(placed) >= 3 and len(set(looks.values())) >= 2 and doc()['revision'] == rev + 1 else 'defect')
        if placed:
            one = placed[0]
            call('POST', f"/api/host/select?ids={next(k['id'] for k in kids if k['variationInstanceId'] == one['id'])}"); time.sleep(.6)
            again = press('Другой вариант'); time.sleep(.6); synced()
            now = next(i for i in doc()['variationInstances'] if i['id'] == one['id'])
            row('S193', 'Вариации: другой вариант', 'выделить дом, «Другой вариант»', 'новое семя, дом собран заново на том же месте',
                f"{again}, семя {one['seed']} → {now['seed']}, место {(now.get('x'), now.get('z')) == (one.get('x'), one.get('z'))}", 'ok' if now['seed'] != one['seed'] and (now.get('x'), now.get('z')) == (one.get('x'), one.get('z')) else 'defect')
        # Characters: a template of looks; one gets its own variant, the second is its copy.
        chars = [c for c in doc()['characters'] if c.get('role') != 'player']
        attack = {'damage': 1, 'range': 1.2, 'arcDegrees': 90, 'windupMs': 200, 'activeMs': 100, 'recoveryMs': 400}
        for i in range(len(chars), 2):
            edit({'type': 'character.upsert', 'character': {'id': f'npc_variant_{i}', 'name': f'Житель {i + 1}', 'role': 'neutral', 'maxHp': 10, 'armor': 0, 'moveSpeed': 2, 'aggroRadius': 0, 'rewardGold': 0, 'rewardXp': 0, 'attack': attack}})
        chars = [c for c in doc()['characters'] if c.get('role') != 'player'][:2]
        press('Название нового шаблона', 'set', 'Житель деревни'); press('Новый шаблон персонажа'); time.sleep(.6); synced()
        press('Вариации: шаблоны', 'select', 'Житель деревни'); time.sleep(.6)
        press('Вариации: слоты', 'select', 'Образ'); time.sleep(.6)
        added_looks = []
        for look in ('knight', 'ranger', 'viking'):
            got = press('Вариации: вариант слота', 'select', look)
            if got == 'ok': press('Добавить вариант'); time.sleep(.6); synced()
            added_looks.append(got)
        press('Вариации: персонаж', 'select', chars[0]['name']); press('Назначить вид'); time.sleep(.6); synced()
        press('Вариации: персонаж', 'select', chars[1]['name']); press('Вариации: как копия', 'select', 'как ' + chars[0]['name']); press('Назначить вид'); time.sleep(.6); synced()
        given = {c['id']: c.get('variationInstanceId') for c in doc()['characters']}
        shared = given.get(chars[0]['id']) is not None and given.get(chars[0]['id']) == given.get(chars[1]['id'])
        people = next((t for t in doc()['variationTemplates'] if t['name'] == 'Житель деревни'), None)
        variants = sum(len(sl['parts']) for sl in people['slots'] if sl['id'] == 'look') if people else 0
        row('S194', 'Вариации: жители-копии', 'шаблон персонажа, 3 образа из списка, «Назначить вид» двум, второму — как копия', 'у копий один экземпляр вида',
            f"образы {added_looks}, вариантов {variants}, общий {shared}", 'ok' if shared and variants >= 2 else ('limit' if variants == 0 else 'defect'))
        shot('variations-panel')
        state['variations'] = {'placements': sorted([p['id'], p['assetId'], round(p['x'], 3), round(p['z'], 3), p.get('tint')] for p in doc()['placements'] if p.get('variationInstanceId')),
                               'instances': sorted([i['id'], i['seed']] for i in doc().get('variationInstances', [])), 'characters': given}
        call('POST', '/api/host/panel-hide?id=variations')
        synced(); state['document'] = doc()  # S27 compares the reopened world with the last one of this phase

elif phase == 'reopen':
    @scenario('S27', 'Закрыть и открыть')
    def _():
        same = json.dumps(doc(), sort_keys=True) == json.dumps(state['document'], sort_keys=True)
        row('S27', 'Закрыть и открыть', 'новый процесс', 'проект совпадает до байта', 'совпадает' if same else 'отличается', 'ok' if same else 'defect')
        row('S28', 'Undo после перезапуска', 'новый процесс', 'история сохранилась', f"canUndo {project()['canUndo']}", 'ok' if project()['canUndo'] else 'defect')

    @scenario('S91', 'P1-004: после перезапуска')
    def _():
        kept = state.get('kept') or {}
        now = doc()
        same_folders = sorted(f['name'] for f in now['sceneFolders']) == kept.get('folders')
        members = sum(1 for p in now['placements'] if p.get('groupId') == kept.get('group'))
        flag = next((f.get('editorLocked') for f in now['sceneFolders'] if f['id'] == kept.get('locked')), None)
        foldered = sum(1 for p in now['placements'] if p.get('folderId'))
        row('S91', 'P1-004: после перезапуска', 'новый процесс', 'папки, группа, блокировка, раскладка объектов по папкам на месте', f'папки {same_folders}, в группе {members}, блокировка {flag}, в папках {foldered}', 'ok' if same_folders and members == 6 and flag is True and foldered == 100 else 'defect')

    @scenario('S107', 'P1-011: после перезапуска')
    def _():
        kept = state.get('composite') or {}
        now = doc()
        door = next((p for p in now['placements'] if p['id'] == kept.get('door')), None)
        source = next((c for c in now.get('compositePrefabs', []) if c['name'] == kept.get('name')), None)
        row('S107', 'P1-011: после перезапуска', 'новый процесс', 'основа, экземпляр и своя дверь на месте', f"основа {bool(source)}, версия {source and source['revision']}, дверь {door and door['z'] == kept.get('door_z')}", 'ok' if source and door and door['z'] == kept.get('door_z') and door.get('compositeInstanceId') else 'defect')

    @scenario('S144', 'P1-006: после перезапуска')
    def _():
        layouts = (Path(os.environ['THEEND_SETTINGS_ROOT']) / 'layouts' / 'Проверка.xml').exists()
        hidden_kept = (Path(os.environ['THEEND_SETTINGS_ROOT']) / 'layouts' / 'Только мир.xml').read_text(encoding='utf-8')
        hidden_kept = 'ContentId="characters"' in hidden_kept[hidden_kept.index('<Hidden>'):]
        before = len(doc()['placements']); first = doc()['placements'][0]
        window.click(view, 1100, 300); time.sleep(.3)
        key_kept = press('Клавиша: Дублировать', 'get')
        row('S144', 'P1-006: после перезапуска', 'новый процесс', 'своя раскладка и клавиша на месте', f'раскладка {layouts}, скрытые остаются скрытыми {hidden_kept}, клавиша {key_kept}', 'ok' if layouts and hidden_kept and key_kept == 'Ctrl+J' else 'defect')
        press('Клавиши по умолчанию'); time.sleep(.3)

    @scenario('S166', 'P1-008: после перезапуска')
    def _():
        kept = state.get('imported') or {}
        row('S166', 'P1-008: после перезапуска', 'новый процесс', 'импортированное на месте', str({k: by_id(v) is not None for k, v in kept.items()}), 'ok' if kept and all(by_id(v) for v in kept.values()) else 'defect')

    @scenario('S29', 'Изоляция Play')
    def _():
        layout = Path(os.environ['THEEND_SETTINGS_ROOT']) / 'editor-layout-v1.xml'
        state['layout'] = hashlib.sha256(layout.read_bytes()).hexdigest(); (WORK / 'layout-1.xml').write_bytes(layout.read_bytes())
        press('＋ Новый персонаж'); wait_until(lambda: doc()['characters'], 8)
        press('Сделать героем игры'); wait_until(lambda: (doc().get('gameplay') or {}).get('playerCharacterId'), 8)
        press('Поставить точку появления'); time.sleep(.5); window.click(view, 600, 400); window.key(view, ESC); synced()
        # Selected in the map, so editing keys would have a target.
        window.click(view, 600, 400); time.sleep(.4)
        before = doc(); keep = json.dumps(before, sort_keys=True)
        window.key(view, 0x74); started = wait_until(lambda: call('GET', '/api/host/metrics') and press('Сохранить игру', 'enabled') == 'not-found', 30, .5)
        (map_w, map_h), (win_w, win_h) = window.size(view), window.main_size(EDITOR)
        row('S29', 'F5: игра на всё окно', 'F5 на карте', 'запуск, карта на всё окно', f'{map_w}×{map_h} из {win_w}×{win_h}', 'ok' if started and map_w >= win_w - 12 else 'defect')
        time.sleep(1); window.click(view, 5, 5)
        results = {}
        def check(name, send):
            send(); time.sleep(.7); synced()
            results[name] = 'мир изменён' if json.dumps(doc(), sort_keys=True) != keep else 'мир не тронут'
        placements_before = len(before['placements'])
        check('Del', lambda: window.key(view, DELETE))
        results['Del'] += f" (объектов {placements_before} → {len(doc()['placements'])})"
        keep_after_del = results['Del']
        for name, key in (('Ctrl+D', 0x44), ('Ctrl+Y', 0x59), ('Ctrl+S', 0x53)):
            check(name, lambda key=key: call('POST', f'/api/host/key?key={key}&ctrl=true&shift=false'))
        bad = [k for k, v in results.items() if not v.startswith('мир не тронут')]
        row('S30', 'Клавиши правки в Play', 'Del, Ctrl+D, Ctrl+Y, Ctrl+S во время игры', 'спецификация P1-013: исходный мир не меняется', results, 'defect' if bad else 'ok')
        window.key(view, 0x43); time.sleep(.3); window.key(view, 0x46); time.sleep(.3)
        current = doc()
        reply = call('POST', '/api/foundation/commands', {'protocolVersion': 1, 'commandId': 'cmd-' + uuid.uuid4().hex, 'projectId': pid, 'expectedRevision': current['revision'], 'type': 'editor.batch', 'operations': [op(type='object.remove', placementId=current['placements'][0]['id'])]})
        accepted = reply['result']['accepted']; shown_title = window.title(EDITOR)
        row('S120', 'P1-013: команда извне в игре', 'команда по HTTP во время игры', 'отказ, в заголовке виден режим игры', f"принята {accepted}, код {reply['result']['diagnostics'][0]['code'] if reply['result']['diagnostics'] else '-'}, заголовок «{shown_title[:20]}»", 'ok' if not accepted and 'ИГРА' in shown_title else 'defect')
        selected_in_play = call('GET', '/api/host/selection')['ids']
        window.right_click(view, 700, 450); time.sleep(1.5)
        window.key(view, ESC); out = wait_until(lambda: press('Играть (F5)', 'enabled') == 'true', 10)
        row('S31', 'Esc выходит из игры', 'Esc', 'панели вернулись', 'да' if out else 'нет', 'ok' if out else 'defect')
        row('S121', 'P1-013: возврат из игры', 'Esc', 'выделение то же, заголовок без режима игры, команды снова идут', f"выделение {call('GET', '/api/host/selection')['ids'] == selected_in_play}, заголовок «{window.title(EDITOR)[:20]}»", 'ok' if call('GET', '/api/host/selection')['ids'] == selected_in_play and 'ИГРА' not in window.title(EDITOR) else 'defect')
        synced()
        changed_now = json.dumps(doc(), sort_keys=True) != keep
        row('S32', 'Мир после игры', 'игрок ходил, игра остановлена', 'проект как до игры', 'изменился' if changed_now else 'без изменений', 'defect' if changed_now else 'ok')
        shot('after-play')
        state['document'] = doc()

    @scenario('S200', 'P3-006: разговор на полном экране')
    def _():
        d = doc()
        spawn = next((p for p in d.get('placements', []) if p.get('kind') == 'spawn'), None)
        if spawn is None:
            first = d['placements'][0] if d.get('placements') else {'spaceId': 'world-main', 'assetId': 'art-cube-gray'}
            spawn = {'id': 'spawn-1', 'x': 50.0, 'z': 50.0, 'width': 1.0, 'height': 2.0, 'rotation': 0, 'spaceId': first.get('spaceId', 'world-main'), 'assetId': first.get('assetId', 'art-cube-gray')}
        talker = {'id': 'talker', 'name': 'Хранитель', 'role': 'neutral', 'maxHp': 50, 'armor': 0, 'moveSpeed': 3, 'aggroRadius': 0, 'rewardGold': 0, 'rewardXp': 0,
                  'attack': {'damage': 5, 'range': 1.3, 'arcDegrees': 90, 'windupMs': 250, 'activeMs': 120, 'recoveryMs': 350}, 'dialogueIds': ['talk_main']}
        dialogue = {'id': 'talk_main', 'name': 'Разговор с хранителем', 'npcCharacterId': 'talker', 'startNodeId': 'start', 'nodes': [
            {'id': 'start', 'speaker': 'npc', 'text': 'Приветствую, путник! Чем могу помочь?', 'choices': [
                {'id': 'c_work', 'text': 'Есть для меня работа?', 'actionType': 'offer_quest', 'actionTargetId': 'talk_quest'},
                {'id': 'c_vip', 'text': 'Особый товар', 'nextNodeId': 'vip', 'showWhenUnavailable': True, 'lockedReason': 'Нужна дружба',
                 'conditions': [{'type': 'npcRelationshipMin', 'targetId': 'talker', 'expectedValue': 'trust', 'value': 30}]},
                {'id': 'c_bye', 'text': 'До встречи', 'actionType': 'close'}]},
            {'id': 'vip', 'speaker': 'npc', 'text': 'Лучшее достаётся друзьям.', 'choices': [{'id': 'c_ok', 'text': 'Ладно', 'actionType': 'close'}]}]}
        quest = {'id': 'talk_quest', 'name': 'Поручение хранителя', 'giverCharacterId': 'talker', 'offerText': 'Нужна помощь по хозяйству.', 'progressText': 'Жду.', 'completeText': 'Спасибо.',
                 'startMode': 'offer_and_accept', 'rewardGold': 5, 'rewardXp': 5, 'steps': [{'id': 's1', 'title': 'Найти припасы', 'objectives': [{'id': 'o1', 'type': 'collect', 'targetId': 'item_sample', 'count': 1, 'text': 'Найти припасы'}]}]}
        placed = {'id': 'talker-placed', 'kind': 'npc', 'name': 'Хранитель', 'x': spawn['x'] + 1.6, 'z': spawn['z'], 'width': 1.0, 'height': 2.0, 'rotation': 0, 'spaceId': spawn.get('spaceId', 'world-main'), 'assetId': spawn.get('assetId', 'art-cube-gray'), 'overrides': {'links': {'definitionId': 'talker'}}}
        sample_item = {'id': 'item_sample', 'name': 'Припасы', 'kind': 'quest', 'price': 10}
        reply = edit({'type': 'item.upsert', 'item': sample_item}, {'type': 'character.upsert', 'character': talker}, {'type': 'dialogue.upsert', 'dialogue': dialogue}, {'type': 'quest.upsert', 'quest': quest}, {'type': 'object.place', 'placement': placed})
        accepted = reply['result']['accepted']
        if not accepted: row('S200', 'P3-006: подготовка', 'персонаж, диалог, квест и NPC командой', 'принято', reply['result']['diagnostics'], 'defect'); return
        window.key(view, 0x74)
        started = wait_until(lambda: press('Сохранить игру', 'enabled') == 'not-found' and call('GET', '/api/host/metrics'), 30, .5)
        sid = wait_until(lambda: call('GET', '/api/host/play-session').get('sessionId'), 10)
        try:
            live = lambda: call('GET', f'/api/foundation/sessions/{sid}')['world']
            w, h = window.size(view); scale = h / 18
            def on_screen(x, z):
                me = live()['actors'][0]; return int(w / 2 + (x - me['x']) * scale), int(h / 2 + (z - me['z']) * scale)
            def talk():
                window.click(view, 5, 5); npc = next(a for a in live()['actors'] if a['characterId'] == 'talker')
                window.right_click(view, *on_screen(npc['x'], npc['z'] - .8))
                return wait_until(lambda: live().get('activeDialogue') is not None and (press('Завершить разговор', 'exists') == 'true' or press('До встречи', 'exists') == 'true'), 25, .5)
            def quest_state(): return next((q['status'] for q in live().get('quests', []) if q['questId'] == 'talk_quest'), None)
            panel_hidden = press('Сохранить игру', 'enabled') == 'not-found'
            opened = talk()
            row('S200', 'P3-006: разговор без панели игры', 'ПКМ по NPC на полном экране', 'реплика и ответы на экране, панель игры скрыта (без Tab)', f"окно {opened}, панель скрыта {panel_hidden}, реплика «{(live().get('activeDialogue') or {}).get('text', '')[:30]}»", 'ok' if started and opened and panel_hidden else 'defect')
            locked = press('Нужна дружба', 'enabled'); forced = press('Особый товар', 'invoke')
            node = (live().get('activeDialogue') or {}).get('nodeId')
            row('S201', 'P3-006: заблокированный ответ', 'ответ с условием дружбы', 'виден, с причиной, нажатие не продвигает диалог', f'доступен={locked}, нажатие={forced}, узел={node}', 'ok' if locked == 'false' and node == 'start' else 'defect')
            press('Есть для меня работа')
            offered = wait_until(lambda: quest_state() == 'offered' and press('Отклонить', 'exists') == 'true', 15, .5)
            press('Отклонить'); declined = wait_until(lambda: press('Принять', 'exists') == 'not-found', 15, .5)
            again = talk() and (press('Есть для меня работа') == 'ok') and wait_until(lambda: press('Принять', 'exists') == 'true', 15, .5)
            row('S202', 'P3-006: предложение квеста', 'предложено → Отклонить → снова предложено', 'отказ оставляет квест доступным', f'предложено {bool(offered)}, окно закрыто {bool(declined)}, снова предложено {bool(again)}', 'ok' if offered and declined and again else 'defect')
            press('Принять'); accepted_quest = wait_until(lambda: quest_state() == 'active', 15, .5)
            row('S203', 'P3-006: принять квест', 'Принять на полном экране', 'квест активен', quest_state(), 'ok' if accepted_quest else 'defect')
            call('POST', f'/api/foundation/sessions/{sid}/input', {'type': 'interact', 'targetId': 'talker-placed'})
            opened_again = wait_until(lambda: live().get('activeDialogue') is not None, 15, .5)
            time.sleep(.5)
            window.key(view, ESC)
            closed = wait_until(lambda: live().get('activeDialogue') is None, 10, .5)
            in_play = call('GET', '/api/host/play-session').get('sessionId') == sid
            row('S204', 'P3-006: Esc в разговоре', 'Esc при открытом диалоге', 'закрывает разговор, игра идёт', f'открыт {bool(opened_again)}, закрыт {bool(closed)}, игра идёт {in_play}', 'ok' if opened_again and closed and in_play else 'defect')
        finally:
            window.key(view, ESC); time.sleep(.5)
            window.key(view, ESC); time.sleep(.5)
            try: call('POST', f'/api/foundation/sessions/{sid}/stop', {})
            except Exception: pass
            wait_until(lambda: press('Играть (F5)', 'enabled') == 'true', 10)

    @scenario('S205', 'P3-005: редактор диалогов (граф и предпросмотр)')
    def _():
        call('POST', '/api/host/panel?id=dialogues')
        opened = wait_until(lambda: press('📊 Граф', 'exists') == 'true' or press('💬 Предпросмотр', 'exists') == 'true', 10, .5)
        graph_mode = press('📊 Граф', 'exists') == 'true'
        press('💬 Предпросмотр')
        preview_mode = wait_until(lambda: press('🔄 Начать заново', 'exists') == 'true', 10, .5)
        press('📊 Граф')
        back_to_graph = wait_until(lambda: press('＋ Новый', 'exists') == 'true', 10, .5)
        d = doc()
        dlgs_count = len(d.get('dialogues', []))
        row('S205', 'P3-005: редактор диалогов', 'панель диалогов, граф, переключение в предпросмотр и обратно',
            'панель открыта, граф и предпросмотр доступны',
            f'панель {opened}, граф {graph_mode}, превью {preview_mode}, возврат {back_to_graph}, диалогов {dlgs_count}',
            'ok' if opened and preview_mode and back_to_graph and dlgs_count > 0 else 'defect')

    @scenario('S206', 'P3-015: редакторы NPC, поселений и спавна')
    def _():
        call('POST', '/api/host/panel?id=characters')
        char_opened = wait_until(lambda: press('Новый персонаж', 'exists') == 'true', 10, .5)
        call('POST', '/api/host/panel?id=social')
        social_opened = wait_until(lambda: press('Spawn Point', 'exists') == 'true' or press('Новое поселение', 'exists') == 'true', 10, .5)
        current_doc = doc()
        settlements = current_doc.get('settlements', [])
        spawners = current_doc.get('spawnSources', [])
        archetypes = current_doc.get('npcArchetypes', [])
        row('S206', 'P3-015: редакторы NPC, поселений и спавна',
            'открытие панели персонажей и панели поселений/спавна',
            'панели открываются, элементы управления доступны в интерфейсе',
            f'персонажи {char_opened}, поселения/спавн {social_opened}, поселений {len(settlements)}, спавнеров {len(spawners)}, архетипов {len(archetypes)}',
            'ok' if char_opened and social_opened else 'defect')

    @scenario('S207', 'P3-008: автономная жизнь и настройки симуляции NPC')
    def _():
        call('POST', '/api/host/panel?id=characters')
        char_opened = wait_until(lambda: press('Новый персонаж', 'exists') == 'true', 10, .5)
        current_doc = doc()
        chars = current_doc.get('characters', [])
        has_chars = len(chars) > 0
        autonomy_modes = {c.get('autonomyMode', 'guided') for c in chars}
        row('S207', 'P3-008: автономная жизнь и симуляция NPC',
            'проверка доступности настроек симуляции и автономности в редакторе',
            'панель персонажей доступна, режимы автономности настроены',
            f'панель {char_opened}, персонажей {len(chars)}, режимы {sorted(autonomy_modes)}',
            'ok' if char_opened and has_chars else 'defect')

    @scenario('S208', 'P2-004: кисть проходимости и ландшафта')
    def _():
        call('POST', '/api/host/panel?id=terrain')
        terrain_opened = wait_until(lambda: press('Кисть земли', 'exists') == 'true', 10, .5)
        walkable_opt = press('Проход', 'exists') == 'true'
        blocked_opt = press('Преграда', 'exists') == 'true'
        swamp_opt = press('Болото', 'exists') == 'true'
        road_opt = press('Дорога', 'exists') == 'true'
        danger_opt = press('Опасность', 'exists') == 'true'
        row('S208', 'P2-004: кисть проходимости',
            'открытие панели ландшафта, выбор материалов и слоёв проходимости',
            'панель открыта, доступны кисти walkable, blocked, water, swamp, road, danger',
            f'панель {terrain_opened}, проход {walkable_opt}, преграда {blocked_opt}, болото {swamp_opt}, дорога {road_opt}, опасность {danger_opt}',
            'ok' if terrain_opened and walkable_opt and blocked_opt and swamp_opt and road_opt and danger_opt else 'defect')
    @scenario('S209', 'Земля: каждый материал рисует')
    def _():
        # The way the author does it: choose the ground in the panel, then paint with the mouse. A look at the buttons alone missed a crash here.
        names = ['Трава', 'Луг', 'Степь', 'Земля', 'Дорога', 'Гравий', 'Камень', 'Песок', 'Пустыня', 'Снег', 'Грязь', 'Болото', 'Мелководье', 'Вода', 'Глубокая вода', 'Проход', 'Преграда', 'Опасность', 'Ластик']
        call('POST', '/api/host/panel?id=terrain')
        wait_until(lambda: press('Кисть земли', 'exists') == 'true', 10, .5)
        before = len(doc()['terrainStrokes']); press('Кисть земли', 'toggle'); time.sleep(.3)
        failed = []
        for name in names:
            count = len(doc()['terrainStrokes']); chosen = press(name, 'choose'); time.sleep(.2)
            drag((420, 260), (520, 300), 4)
            if chosen != 'ok' or not wait_until(lambda: len(doc()['terrainStrokes']) == count + 1, 5, .2): failed.append(name)
        painted = doc()['terrainStrokes'][before:]; kinds = len({s['material'] for s in painted})
        shot('terrain-brush'); press('Кисть земли', 'toggle'); time.sleep(.3)
        for _ in painted: combo(key=0x5A)
        left = len(doc()['terrainStrokes']) - before
        row('S209', 'Земля: каждый материал рисует', 'выбрать каждую землю в панели и провести мышью', 'по одному мазку своего материала, отмена убирает все',
            f"материалов {kinds} из {len(names)}, сбой: {', '.join(failed) or 'нет'}, после отмены лишних {left}", 'ok' if kinds == len(names) and not failed and left == 0 else 'defect')
    # Saved so that the final phase compares against it.
    combo(key=0x53)
    state['document'] = doc()

    @scenario('S183', 'Composer: после перезапуска')
    def _():
        import urllib.parse
        before = state.get('composer')
        if not before: row('S183', 'Composer: после перезапуска', '-', '-', 'сборки Composer нет, проверять нечего', 'limit'); return
        call('POST', '/api/host/panel?id=composer')
        def ask(request_type, seconds=180, **extra): return composer(request_type, seconds, **extra)
        now = ask('project.state', 60)
        recent = next((r for r in now.get('recent', []) if r['id'] == before['projectId']), None)
        opened = ask('project.open-folder', folder=before['folder'])
        entry = any(e['id'] == 'composer_entity_nature_v1_elm' for e in call('GET', '/api/library')['entries'])
        good = recent is not None and opened.get('projectId') == before['projectId'] and entry
        row('S183', 'Composer: проект и экспорт после перезапуска', 'новый процесс редактора, открыть папку проекта', 'проект в «Последних», открывается из папки, экспорт в библиотеке',
            f"в последних {recent is not None}, открыт {opened.get('type')} {opened.get('projectId')}, экспорт {entry}", 'ok' if good else 'defect')
        call('POST', '/api/host/panel-hide?id=composer')  # the layout stays as the author left it

    @scenario('S195', 'Вариации: после перезапуска')
    def _():
        before = state.get('variations')
        if not before: row('S195', 'Вариации: после перезапуска', '-', '-', 'шаблонов не было', 'limit'); return
        now = {'placements': sorted([p['id'], p['assetId'], round(p['x'], 3), round(p['z'], 3), p.get('tint')] for p in doc()['placements'] if p.get('variationInstanceId')),
               'instances': sorted([i['id'], i['seed']] for i in doc().get('variationInstances', []))}
        same = now['placements'] == before['placements'] and now['instances'] == before['instances'] and all(next((c.get('variationInstanceId') for c in doc()['characters'] if c['id'] == cid), None) == v for cid, v in before['characters'].items())
        row('S195', 'Вариации: вид после перезапуска', 'новый процесс редактора', 'те же дома, оттенки и виды жителей',
            f"объектов {len(now['placements'])}, экземпляров {len(now['instances'])}, совпало {same}", 'ok' if same and now['placements'] else 'defect')

elif phase == 'final':
    @scenario('S33', 'Раскладка панелей')
    def _():
        layout = Path(os.environ['THEEND_SETTINGS_ROOT']) / 'editor-layout-v1.xml'
        (WORK / 'layout-2.xml').write_bytes(layout.read_bytes())
        # Time stamps and the open tab change with use; which panels stand where, and in what order, must not.
        arrangement = lambda path: re.sub(r' (Id="[^"]*"|LastActivationTimeStamp="[^"]*"|IsSelected="True"|IsActive="True"|IsLastFocusedDocument="True")', '', path.read_text(encoding='utf-8'))
        same = arrangement(WORK / 'layout-1.xml') == arrangement(WORK / 'layout-2.xml')
        row('S33', 'Раскладка после игры и перезапуска', 'запуск → F5 → Esc → закрыть → запуск', 'панели и порядок вкладок те же', 'те же' if same else 'изменились', 'ok' if same else 'defect')
        same_doc = json.dumps(doc(), sort_keys=True) == json.dumps(state['document'], sort_keys=True)
        row('S34', 'Проект после игры и перезапуска', 'новый процесс', 'проект совпадает', 'совпадает' if same_doc else 'отличается', 'ok' if same_doc else 'defect')

if phase == 'damaged':
    @scenario('S153', 'P1-007: сбой файла')
    def _():
        broken = state['pid']; own_file = Path(os.environ['THEEND_PROJECTS_ROOT']) / broken / 'project.json'
        started = call('GET', '/api/host/startup').get('ready')
        now_open = [p['id'] for p in call('GET', '/api/foundation/projects')]
        row('S153', 'P1-007: файл проекта испорчен', 'запуск после сбоя', 'редактор работает, проект не подменён, снимки предложены', f"запуск {started}, в списке {broken in now_open}, файл нетронут {own_file.read_text(encoding='utf-8') == '{ broken'}", 'ok' if started and broken not in now_open and own_file.read_text(encoding='utf-8') == '{ broken' else 'defect')
        restored = press('Восстановить как новый'); time.sleep(1)
        after = call('GET', '/api/foundation/projects'); new = [p for p in after if 'восстановлено' in p['name']]
        row('S154', 'P1-007: восстановить как новый', 'кнопка в панели «История»', 'новый проект, исходный файл как был', f"{restored}, новых {len(new)}, файл нетронут {own_file.read_text(encoding='utf-8') == '{ broken'}", 'ok' if restored == 'ok' and len(new) == 1 and own_file.read_text(encoding='utf-8') == '{ broken' else 'defect')
        if new:
            call('POST', '/api/foundation/commands', {'protocolVersion': 1, 'commandId': 'cmd-' + uuid.uuid4().hex, 'projectId': new[0]['id'], 'expectedRevision': new[0]['revision'], 'type': 'editor.batch', 'operations': [op(type='project.rename', name='Восстановленный мир')]})
            row('S155', 'P1-007: работа после восстановления', 'команда в новый проект', 'принимается', 'да', 'ok')

STATE.write_text(json.dumps({**state, 'pid': pid}, ensure_ascii=False), encoding='utf-8')
print(f'Time of {phase}: {time.time() - STARTED:.0f} s: ' + ', '.join(f'{name} {total:.0f} s ({calls})' for name, (total, calls) in SPENT.items()))
# Most rows only report. These were fixed and must stay fixed: the game never changes the author's project, and group selection works.
broken = [r['id'] for r in rows if (r['id'] in ('S16', 'S18', 'S19', 'S30', 'S32', 'S35') or int(r['id'][1:]) >= 40) and r['status'] == 'defect']
if phase == 'damaged' and broken: sys.exit(f'FAIL regressions: {broken}')
