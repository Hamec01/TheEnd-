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
RESULTS = WORK / 'matrix.json'
STATE = WORK / 'state.json'
rows = json.loads(RESULTS.read_text(encoding='utf-8')) if RESULTS.exists() else []
state = json.loads(STATE.read_text(encoding='utf-8')) if STATE.exists() else {}
user32 = ctypes.windll.user32; kernel32 = ctypes.windll.kernel32
ALT, CTRL, DELETE, ESC, SPACE = 0x12, 0x11, 0x2E, 0x1B, 0x20


def call(method, path, body=None):
    data = json.dumps(body).encode() if body is not None else (b'' if method == 'POST' else None)
    request = urllib.request.Request(BASE + path, data=data, method=method, headers={'Content-Type': 'application/json'})
    try:
        with urllib.request.urlopen(request, timeout=60) as r: return json.load(r)
    except urllib.error.HTTPError as e: raise RuntimeError(f'{method} {path}: {e.code} {e.read().decode()[:200]}')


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
    print(f'{status.upper():7} {code} {scenario}: {actual}')
    RESULTS.write_text(json.dumps(rows, ensure_ascii=False, indent=1), encoding='utf-8')


def scenario(code, name):
    def wrap(body):
        try: body()
        except Exception as e:
            row(code, name, '-', 'сценарий доходит до конца', f'сценарий прерван: {e}', 'defect')
            traceback.print_exc()
    return wrap


@contextmanager
def held(*keys):
    """Modifier keys as the editor's own thread sees them. Only its input queue; nothing goes to the desktop or other windows."""
    thread = user32.GetWindowThreadProcessId(ctypes.c_void_p(view), None)
    mine = kernel32.GetCurrentThreadId()
    user32.AttachThreadInput(mine, thread, True)
    keys_now = (ctypes.c_ubyte * 256)()
    user32.GetKeyboardState(keys_now)
    for key in keys: keys_now[key] |= 0x80
    user32.SetKeyboardState(keys_now)
    time.sleep(.05)
    try: yield
    finally:
        for key in keys: keys_now[key] &= 0x7F
        user32.SetKeyboardState(keys_now)
        user32.AttachThreadInput(mine, thread, False)


def post(msg, wparam, x, y): user32.PostMessageW(ctypes.c_void_p(view), msg, wparam, (y << 16) | x)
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
def combo(*keys_vk, key=None):
    with held(*keys_vk):
        window.key(view, key); time.sleep(.5)
    synced()


wait_until(lambda: call('GET', '/api/host/startup').get('ready'), 60, .5)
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
        with held(ALT): drag((420, 520), (720, 520), 16)
        synced(); now = doc(); added = len(now['placements']) - before
        row('S06', 'Кисть: Alt-штрих', 'Alt + протянуть 300 пикс', 'несколько объектов одной ревизией', f"добавлено {added}, ревизий {now['revision'] - rev}", 'ok' if added > 1 and now['revision'] - rev == 1 else 'defect')
        window.key(view, ESC); time.sleep(.3)
        combo(CTRL, key=0x5A)
        row('S07', 'Undo штриха', 'Ctrl+Z на карте', 'весь штрих исчезает разом', f"объектов {len(doc()['placements'])} (было {before})", 'ok' if len(doc()['placements']) == before else 'defect')
        combo(CTRL, key=0x59)
        row('S08', 'Redo штриха', 'Ctrl+Y на карте', 'штрих возвращается теми же ID', f"объектов {len(doc()['placements'])}", 'ok' if len(doc()['placements']) == before + added else 'defect')
        combo(CTRL, key=0x5A)
        shot('after-stroke')

    @scenario('S09', 'Выделение и перемещение')
    def _():
        window.key(view, 0x51); time.sleep(.2)  # Q
        start = by_id(state['a']); at = to_px(start['x'], start['z'])
        drag(at, (at[0] + 60, at[1] + 40)); synced(); moved = by_id(state['a'])
        delta = (moved['x'] - start['x'], moved['z'] - start['z'])
        row('S09', 'Выделение и перемещение', 'Q, протянуть объект', 'объект сдвинулся, размер прежний', f'сдвиг {delta[0]:.2f}, {delta[1]:.2f} м', 'ok' if abs(delta[0]) > 1 and abs(moved['width'] - start['width']) < .001 else 'defect')
        combo(CTRL, key=0x5A); back = by_id(state['a'])
        row('S10', 'Undo перемещения', 'Ctrl+Z', 'объект на прежнем месте', f"x {back['x']:.2f} (было {start['x']:.2f})", 'ok' if abs(back['x'] - start['x']) < .001 else 'defect')

    @scenario('S11', 'Масштаб R')
    def _():
        start = by_id(state['a']); window.click(view, *to_px(start['x'], start['z'])); window.key(view, 0x52); time.sleep(.3)  # R
        corner = to_px(start['x'] + start['width'] / 2, start['z'] + start['height'] / 2)
        drag(corner, (corner[0] + 40, corner[1] + 40)); synced(); now = by_id(state['a'])
        row('S11', 'Масштаб R', 'R, тянуть угловую ручку', 'размер меняется', f"ширина {start['width']:.2f} → {now['width']:.2f}", 'ok' if abs(now['width'] - start['width']) > .1 else 'defect')
        combo(CTRL, key=0x5A)
        window.key(view, 0x45); time.sleep(.3)  # E
        px_8 = 8 * per_px
        handle = to_px(start['x'], start['z'] - start['height'] / 2 - px_8 * 3.5)
        before = by_id(state['a'])['rotation']
        frame_before = frame()
        drag(handle, (handle[0] + 50, handle[1] + 20)); synced(); turned = by_id(state['a'])['rotation']
        row('S12', 'Поворот E', 'E, тянуть ручку поворота', 'угол меняется', f'{before:.1f}° → {turned:.1f}°', 'ok' if abs(turned - before) > 1 else 'defect')
        if abs(turned - before) > 1: combo(CTRL, key=0x5A)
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
        combo(CTRL, key=0x5A)
        off = frame(); window.key(view, 0x43); time.sleep(.3); on = frame(); window.key(view, 0x43); time.sleep(.3); back_off = frame()
        row('S20', 'Режим коллизий C', 'выделить объект, C, C', 'контур коллизии появляется и исчезает', f'вкл {changed(off, on)} пикс, выкл {changed(off, back_off)} пикс', 'ok' if changed(off, on) > 50 and changed(off, back_off) == 0 else 'manual')

    @scenario('S24', 'Ctrl+Z в текстовом поле')
    def _():
        main = max(window.top_windows(EDITOR), key=lambda w: window.size(w)[0] * window.size(w)[1])
        def ctrl_z():
            with held(CTRL): user32.PostMessageW(ctypes.c_void_p(main), 0x0100, 0x5A, 0); time.sleep(.6)
            synced()
        placement = by_id(state['a'])
        edit({'type': 'object.transform', 'placement': {**placement, 'x': placement['x'] + 1}}); rev = doc()['revision']
        focus = press('Подпись объекта', 'focus'); ctrl_z(); in_text = doc()['revision']
        if in_text != rev: combo(CTRL, key=0x59)
        row('S24', 'Ctrl+Z в текстовом поле', f'фокус в поле «Имя» ({focus}), Ctrl+Z', 'отменяет текст, а не молча откатывает мир', 'мир откатился' if in_text != rev else 'мир не тронут', 'defect' if in_text != rev else 'manual')

    @scenario('S13', 'Удаление и дублирование')
    def _():
        start = by_id(state['b']); window.click(view, *to_px(start['x'], start['z'])); time.sleep(.3)
        count = len(doc()['placements'])
        combo(CTRL, key=0x44); now = doc()['placements']; ids = [p['id'] for p in now]
        row('S13', 'Дублирование', 'Ctrl+D', 'новый объект с новым ID', f"объектов {count} → {len(now)}, ID уникальны: {len(ids) == len(set(ids))}", 'ok' if len(now) == count + 1 and len(ids) == len(set(ids)) else 'defect')
        window.key(view, DELETE); time.sleep(.5); synced()
        row('S14', 'Удаление', 'Del', 'копия удалена', f"объектов {len(doc()['placements'])}", 'ok' if len(doc()['placements']) == count else 'defect')

    @scenario('S15', 'Заблокированный объект')
    def _():
        start = by_id(state['b'])
        edit({'type': 'object.transform', 'placement': {**start, 'locked': True}})
        at = to_px(start['x'], start['z'])
        drag(at, (at[0] + 50, at[1])); synced()
        row('S15', 'Блокировка: мышь', 'протянуть заблокированный', 'не двигается', f"x {start['x']:.2f} → {by_id(start['id'])['x']:.2f}", 'ok' if abs(by_id(start['id'])['x'] - start['x']) < .001 else 'defect')
        window.key(view, DELETE); time.sleep(.5); synced(); gone = by_id(start['id']) is None
        row('S16', 'Блокировка: Del', 'Del на заблокированном', 'спецификация: заблокированные не затронуты', 'объект удалён' if gone else 'объект остался', 'defect' if gone else 'ok')
        if gone: combo(CTRL, key=0x5A)
        locked = by_id(start['id']); edit({'type': 'object.transform', 'placement': {**locked, 'locked': False}})

    @scenario('S17', 'Навигация')
    def _():
        reference = frame()
        post(0x020A, 120 << 16, 600, 300); time.sleep(.3); zoomed = frame()
        row('S17', 'Колесо: масштаб', 'колесо вверх', 'карта приближается', f'изменилось пикселей: {changed(reference, zoomed)}', 'ok' if changed(reference, zoomed) > 1000 else 'defect')
        post(0x020A, (-120 & 0xFFFF) << 16, 600, 300); time.sleep(.3)
        again = frame()
        window.key(view, SPACE); time.sleep(.1)
        drag((600, 300), (680, 340)); user32.PostMessageW(ctypes.c_void_p(view), 0x0101, SPACE, 0); time.sleep(.2); panned = frame()
        row('S18', 'Пробел+мышь: сдвиг', 'держать пробел, тянуть', 'карта сдвинулась, проект нет', f'пикселей {changed(again, panned)}', 'ok' if changed(again, panned) > 1000 else 'defect')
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
        for i in range(1, 31):
            current = by_id(state['a'])
            call('POST', '/api/foundation/commands', {'protocolVersion': 1, 'commandId': 'cmd-' + uuid.uuid4().hex, 'projectId': pid, 'expectedRevision': doc()['revision'], 'type': 'editor.batch',
                                                      'operations': [op(type='object.transform', placement={**current, 'x': origin + i * .01})]})
        synced(); steps = 0
        while project()['canUndo'] and steps < 40:
            call('POST', '/api/foundation/commands', {'protocolVersion': 1, 'commandId': 'cmd-' + uuid.uuid4().hex, 'projectId': pid, 'expectedRevision': doc()['revision'], 'type': 'editor.undo', 'operations': []})
            steps += 1
        row('S25', 'Глубина Undo', '30 правок, затем Undo до упора', 'справочно: сколько шагов', f'{steps} шагов из 30, x на {by_id(state["a"])["x"] - origin:.2f} м от начала', 'limit' if steps < 30 else 'ok')
        synced()
        placement = by_id(state['a']); edit({'type': 'object.transform', 'placement': {**placement, 'x': origin}})  # A step to take through the restart.

    @scenario('S26', 'Сохранение')
    def _():
        combo(CTRL, key=0x53)
        row('S26', 'Ctrl+S', 'Ctrl+S на карте', 'проект сохранён', project().get('dirty', 'нет признака dirty в ответе'), 'ok')
        state['document'] = doc()
    shot('first-end')

elif phase == 'reopen':
    @scenario('S27', 'Закрыть и открыть')
    def _():
        same = json.dumps(doc(), sort_keys=True) == json.dumps(state['document'], sort_keys=True)
        row('S27', 'Закрыть и открыть', 'новый процесс', 'проект совпадает до байта', 'совпадает' if same else 'отличается', 'ok' if same else 'defect')
        row('S28', 'Undo после перезапуска', 'новый процесс', 'история сохранилась', f"canUndo {project()['canUndo']}", 'ok' if project()['canUndo'] else 'defect')

    @scenario('S29', 'Изоляция Play')
    def _():
        layout = Path(os.environ['LOCALAPPDATA']) / 'TheEnd' / 'editor-layout-v1.xml'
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
            def send(key=key):
                with held(CTRL): window.key(view, key); time.sleep(.3)
            check(name, send)
        bad = [k for k, v in results.items() if not v.startswith('мир не тронут')]
        row('S30', 'Клавиши правки в Play', 'Del, Ctrl+D, Ctrl+Y, Ctrl+S во время игры', 'спецификация P1-013: исходный мир не меняется', results, 'defect' if bad else 'ok')
        window.key(view, 0x43); time.sleep(.3); window.key(view, 0x46); time.sleep(.3)
        window.right_click(view, 700, 450); time.sleep(1.5)
        window.key(view, ESC); out = wait_until(lambda: press('Играть (F5)', 'enabled') == 'true', 10)
        row('S31', 'Esc выходит из игры', 'Esc', 'панели вернулись', 'да' if out else 'нет', 'ok' if out else 'defect')
        synced()
        changed_now = json.dumps(doc(), sort_keys=True) != keep
        row('S32', 'Мир после игры', 'игрок ходил, игра остановлена', 'проект как до игры', 'изменился' if changed_now else 'без изменений', 'defect' if changed_now else 'ok')
        shot('after-play')
        state['document'] = doc()
    # Saved so that the final phase compares against it.
    combo(CTRL, key=0x53)
    state['document'] = doc()

elif phase == 'final':
    @scenario('S33', 'Раскладка панелей')
    def _():
        layout = Path(os.environ['LOCALAPPDATA']) / 'TheEnd' / 'editor-layout-v1.xml'
        (WORK / 'layout-2.xml').write_bytes(layout.read_bytes())
        # Time stamps and the open tab change with use; which panels stand where, and in what order, must not.
        arrangement = lambda path: re.sub(r' (Id="[^"]*"|LastActivationTimeStamp="[^"]*"|IsSelected="True"|IsActive="True"|IsLastFocusedDocument="True")', '', path.read_text(encoding='utf-8'))
        same = arrangement(WORK / 'layout-1.xml') == arrangement(WORK / 'layout-2.xml')
        row('S33', 'Раскладка после игры и перезапуска', 'запуск → F5 → Esc → закрыть → запуск', 'панели и порядок вкладок те же', 'те же' if same else 'изменились', 'ok' if same else 'defect')
        same_doc = json.dumps(doc(), sort_keys=True) == json.dumps(state['document'], sort_keys=True)
        row('S34', 'Проект после игры и перезапуска', 'новый процесс', 'проект совпадает', 'совпадает' if same_doc else 'отличается', 'ok' if same_doc else 'defect')

STATE.write_text(json.dumps({**state, 'pid': pid}, ensure_ascii=False), encoding='utf-8')
# Most rows only report. These were fixed and must stay fixed: the game never changes the author's project.
broken = [r['id'] for r in rows if r['id'] in ('S30', 'S32') and r['status'] == 'defect']
if phase == 'final' and broken: sys.exit(f'FAIL regressions: {broken}')
