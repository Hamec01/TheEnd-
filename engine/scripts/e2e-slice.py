"""End-to-end slice against a running editor: library -> world -> Undo -> Publish -> Play -> Save/Load -> quest and arena.
Run it through engine/run-e2e-slice.ps1, which starts the editor on an isolated projects folder. Exit 1 on any failure."""
import importlib.util, json, sys, time, urllib.request, uuid
from pathlib import Path

sys.stdout.reconfigure(encoding='utf-8')
OUT = Path(sys.argv[1]) if len(sys.argv) > 1 else Path.cwd()
spec = importlib.util.spec_from_file_location('arena', Path(__file__).with_name('build-arena-map.py'))
arena = importlib.util.module_from_spec(spec); spec.loader.exec_module(arena)
call, BASE = arena.call, arena.BASE
failures = []


def expect(ok, text):
    print(('PASS ' if ok else 'FAIL ') + text)
    if not ok: failures.append(text)


def raw(path):
    with urllib.request.urlopen(BASE + path, timeout=60) as r: return r.read()


for _ in range(120):
    try:
        status = json.loads(raw('/api/host/startup')); break
    except OSError: time.sleep(.5)
else: raise SystemExit('FAIL editor did not answer on ' + BASE)
expect(status['ready'] and status['error'] is None, 'editor is ready without an export queue')

index = call('GET', '/api/library')
expect(len(index['entries']) > 0 and not index['diagnostics'], f"library: {len(index['entries'])} entries, no diagnostics")
expect(len(raw(f"/api/library/{index['entries'][0]['id']}/thumbnail")) > 0, 'library thumbnail is served')

world = arena.build()
pid = world.p['id']; placed = len(world.p['placements'])


def command(kind):
    r = call('POST', '/api/foundation/commands', {'protocolVersion': 1, 'commandId': 'cmd-' + uuid.uuid4().hex, 'projectId': pid,
                                                  'expectedRevision': world.p['revision'], 'type': kind, 'operations': []})
    world.p = r['snapshot']['project']
    return r['result']['accepted']


expect(command('editor.undo') and len(world.p['placements']) == placed - 1, 'undo removes the last placement')
expect(command('editor.redo') and len(world.p['placements']) == placed, 'redo restores it')

publish = f"/api/foundation/projects/{pid}/publish?revision={world.p['revision']}"
package = call('POST', publish, {})
expect(call('POST', publish, {})['hash'] == package['hash'], 'second publish returns the same package')

sid = call('POST', f"/api/foundation/packages/{package['id']}/play", {})['session']['id']
urllib.request.urlopen(urllib.request.Request(f'{BASE}/api/host/play?sessionId={sid}', data=b'', method='POST'), timeout=30).read()
snap = lambda: call('GET', f'/api/foundation/sessions/{sid}')
first = snap()['worldTick']; started = time.perf_counter(); time.sleep(5)
rate = (snap()['worldTick'] - first) / (time.perf_counter() - started)
expect(25 <= rate <= 35, f'simulation ticks at {rate:.1f} Hz (target 30)')
metrics = json.loads(raw('/api/host/metrics'))
expect(metrics['error'] is None and metrics['sprites'] > 0, f"viewport draws {metrics['sprites']} sprites, CPU P95 {metrics['cpuP95Ms']} ms")
frame = raw('/api/host/screenshot'); (OUT / 'e2e-play.png').write_bytes(frame)
expect(len(frame) > 1000, 'viewport frame captured')

call('POST', f'/api/foundation/sessions/{sid}/input', {'type': 'moveTo', 'x': 40, 'z': 40})
time.sleep(1)
saved = call('POST', f'/api/foundation/sessions/{sid}/save', {})
time.sleep(1.5)
expect(snap()['worldTick'] > saved['worldTick'], 'world keeps running after save')
loaded = call('POST', f"/api/foundation/saves/{sid}/load?packageId={package['id']}", {})['session']
hero, restored = saved['world']['actors'][0], loaded['world']['actors'][0]
expect(abs(loaded['worldTick'] - saved['worldTick']) <= 1 and abs(hero['x'] - restored['x']) < .5 and abs(hero['z'] - restored['z']) < .5
       and loaded['world']['bag'] == saved['world']['bag'], 'load restores tick, position and bag')
call('POST', f'/api/foundation/sessions/{sid}/stop', {})

world.marker('enemy', 5, 5, 2, 'Added after the save')
newer = call('POST', f"/api/foundation/projects/{pid}/publish?revision={world.p['revision']}", {})
rebased = call('POST', f"/api/foundation/saves/{sid}/rebase?packageId={newer['id']}", {})['session']
expect(newer['id'] != package['id'] and rebased['packageId'] == newer['id'] and rebased['id'] != sid and rebased['world']['bag'] == saved['world']['bag'],
       'save continues on a newer package in a new session')
call('POST', f"/api/foundation/sessions/{rebased['id']}/stop", {})

result = arena.bot(world)
expect(any('Победа на арене' in e['text'] for e in result['log']), 'bot wins the arena')
expect([q['status'] for q in result['quests']] == ['completed'], 'bot completes the quest')

print(f'{len(failures)} failures' if failures else 'End-to-end slice passed.')
sys.exit(1 if failures else 0)
