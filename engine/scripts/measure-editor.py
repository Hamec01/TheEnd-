"""P1-009: the editor's window under load. What a person feels: how soon a drag reaches the world and the map, how long the map takes to draw, what the Scene panel costs.
Run through engine/run-p1-009.ps1 on an isolated folder. Measures, does not judge.
Usage: measure-editor.py <work folder> <editor pid> <objects>"""
import ctypes, json, sys, time, urllib.request, uuid
from pathlib import Path

import editor_window as window

sys.stdout.reconfigure(encoding='utf-8')
WORK, EDITOR, OBJECTS = Path(sys.argv[1]), int(sys.argv[2]), int(sys.argv[3])
BASE = 'http://127.0.0.1:5388'
user32 = ctypes.windll.user32


def call(method, path, body=None):
    data = json.dumps(body).encode() if body is not None else (b'' if method == 'POST' else None)
    request = urllib.request.Request(BASE + path, data=data, method=method, headers={'Content-Type': 'application/json'})
    with urllib.request.urlopen(request, timeout=300) as r: return json.loads(r.read() or b'null')


def wait(check, seconds=60, every=.01):
    end = time.time() + seconds
    while time.time() < end:
        value = check()
        if value: return value
        time.sleep(every)
    return check()


def op(**fields): return {'name': None, 'width': None, 'depth': None, 'assetId': None, **fields}
def percentile(values, q): return sorted(values)[min(len(values) - 1, int(len(values) * q))]
def summary(values): return {'samples': len(values), 'p50': round(percentile(values, .5), 1), 'p95': round(percentile(values, .95), 1), 'max': round(max(values), 1)}


wait(lambda: call('GET', '/api/host/startup').get('ready'), 120, .5)
view = wait(lambda: window.viewport(EDITOR), 60, .5)
time.sleep(1)
pid = call('GET', '/api/foundation/projects')[0]['id']
doc = lambda: call('GET', f'/api/foundation/projects/{pid}')['project']
# Size of the world follows the number of objects, so density stays that of a village.
world = 100 + int((OBJECTS * 16) ** .5)
call('POST', '/api/foundation/commands', {'protocolVersion': 1, 'commandId': 'cmd-' + uuid.uuid4().hex, 'projectId': pid, 'expectedRevision': doc()['revision'], 'type': 'editor.batch', 'operations': [op(type='world.resize', width=world, depth=world)]})
urllib.request.urlopen(urllib.request.Request(f"{BASE}/api/host/brush?entryId=village_v1_rain_barrel", data=b'', method='POST'), timeout=60).read()
time.sleep(1)
width, height = window.size(view)
window.click(view, width // 2, height // 2); window.key(view, 0x1B); time.sleep(.5)
wait(lambda: doc()['placements'], 10)
sample = doc()['placements'][0]
side = int(OBJECTS ** .5) + 1
batch = [{**sample, 'id': f'o{i}', 'x': 5 + (i % side) * 4.0, 'z': 5 + (i // side) * 4.0, 'name': f'Объект {i}'} for i in range(OBJECTS - 1)]
clock = time.perf_counter()
for start in range(0, len(batch), 2000):
    call('POST', '/api/foundation/commands', {'protocolVersion': 1, 'commandId': 'cmd-' + uuid.uuid4().hex, 'projectId': pid, 'expectedRevision': doc()['revision'], 'type': 'editor.batch', 'operations': [op(type='object.place', placement=p) for p in batch[start:start + 2000]]})
report = {'objects': OBJECTS, 'world': world, 'fillSeconds': round(time.perf_counter() - clock, 1)}
revision = doc()['revision']
wait(lambda: window.title(EDITOR).endswith(f' r{revision}'), 120, .1)
report['refreshAfterFillSeconds'] = round(time.perf_counter() - clock, 1)
time.sleep(1)


def edit_then_shown(placement):
    """From the command to the map holding it: what the author waits for after every edit."""
    start = time.perf_counter()
    current = doc()
    call('POST', '/api/foundation/commands', {'protocolVersion': 1, 'commandId': 'cmd-' + uuid.uuid4().hex, 'projectId': pid, 'expectedRevision': current['revision'], 'type': 'editor.batch', 'operations': [op(type='object.transform', placement=placement)]})
    wait(lambda: window.title(EDITOR).endswith(f" r{current['revision'] + 1}"), 30)
    return (time.perf_counter() - start) * 1000


times = []
for i in range(10):
    target = doc()['placements'][1]
    times.append(edit_then_shown({**target, 'x': target['x'] + (1 if i % 2 else -1)}))
report['commandUntilShownMs'] = summary(times)

# Frames of the map at rest and while it moves.
call('POST', '/api/host/redraw?frames=400'); time.sleep(8)
metrics = call('GET', '/api/host/metrics')
report['frameAtRestMs'] = {'p50': round(metrics['cpuP50Ms'], 2), 'p95': round(metrics['cpuP95Ms'], 2), 'p99': round(metrics['cpuP99Ms'], 2), 'sprites': metrics['sprites'], 'drawCalls': metrics['drawCalls']}
window.control(EDITOR, 'Вся карта'); time.sleep(.3)

# A drag: mouse messages to the object following, then the release.
placement = doc()['placements'][-1]
window.control(EDITOR, 'Вся карта'); time.sleep(.5)
latency = []
for attempt in range(5):
    before = doc()['revision']
    user32.PostMessageW(ctypes.c_void_p(view), 0x0200, 0, (200 << 16) | 200); time.sleep(.05)
    user32.PostMessageW(ctypes.c_void_p(view), 0x0201, 1, (200 << 16) | 200); time.sleep(.05)
    for step in range(10): user32.PostMessageW(ctypes.c_void_p(view), 0x0200, 1, ((200 + step * 3) << 16) | (200 + step * 5)); time.sleep(.016)
    start = time.perf_counter()
    user32.PostMessageW(ctypes.c_void_p(view), 0x0202, 0, ((230) << 16) | 250)
    selected = wait(lambda: call('GET', '/api/host/selection'), 5)
    latency.append((time.perf_counter() - start) * 1000)
    user32.PostMessageW(ctypes.c_void_p(view), 0x0204, 0, (5 << 16) | 5); time.sleep(.05); user32.PostMessageW(ctypes.c_void_p(view), 0x0205, 0, (5 << 16) | 5); time.sleep(.2)
report['releaseUntilAnswerMs'] = summary(latency)
report['windowAnswersWhileBusy'] = 'измерено ответом окна на служебный запрос'

# A rectangle over everything: the selection, the frames, the Scene panel and the Inspector all at once.
start = time.perf_counter()
user32.PostMessageW(ctypes.c_void_p(view), 0x0200, 0, (2 << 16) | 2); time.sleep(.02)
user32.PostMessageW(ctypes.c_void_p(view), 0x0201, 1, (2 << 16) | 2); time.sleep(.02)
user32.PostMessageW(ctypes.c_void_p(view), 0x0200, 1, ((height - 2) << 16) | (width - 2)); time.sleep(.02)
start = time.perf_counter()
user32.PostMessageW(ctypes.c_void_p(view), 0x0202, 0, ((height - 2) << 16) | (width - 2))
chosen = wait(lambda: len(call('GET', '/api/host/selection')['ids']) > 1 and len(call('GET', '/api/host/selection')['ids']), 120, .05)
report['selectAllUntilAnswerMs'] = round((time.perf_counter() - start) * 1000, 1)
report['selectedByRectangle'] = chosen or 0
call('POST', '/api/host/redraw?frames=120'); time.sleep(4)
metrics = call('GET', '/api/host/metrics')
report['frameWithAllSelectedMs'] = {'p50': round(metrics['cpuP50Ms'], 2), 'p95': round(metrics['cpuP95Ms'], 2)}
start = time.perf_counter()
call('POST', '/api/host/key?key=68&ctrl=true&shift=false')
report['duplicateAllMs'] = round((time.perf_counter() - start) * 1000, 1)
wait(lambda: len(doc()['placements']) > OBJECTS, 60, .2)
start = time.perf_counter(); call('POST', '/api/host/key?key=90&ctrl=true&shift=false'); report['undoAfterDuplicateMs'] = round((time.perf_counter() - start) * 1000, 1)
start = time.perf_counter(); window.control(EDITOR, 'Сцена: поиск', 'set', 'Объект 1'); report['sceneSearchMs (включая 1-2 с на запуск проверки)'] = round((time.perf_counter() - start) * 1000, 1)
window.control(EDITOR, 'Сцена: поиск', 'set', '')
(WORK / f'editor-{OBJECTS}.json').write_text(json.dumps(report, ensure_ascii=False, indent=1), encoding='utf-8')
print(json.dumps(report, ensure_ascii=False))
