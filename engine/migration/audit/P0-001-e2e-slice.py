"""P0-001: read-only scenario against an editor started with an isolated THEEND_PROJECTS_ROOT."""
import collections, importlib.util, json, sys, time, urllib.request, uuid
from pathlib import Path

sys.stdout.reconfigure(encoding='utf-8')
OUT = Path(__file__).parent
spec = importlib.util.spec_from_file_location('arena', r'C:\theend\engine\scripts\build-arena-map.py')
arena = importlib.util.module_from_spec(spec); spec.loader.exec_module(arena)
call = arena.call
BASE = arena.BASE

def raw(path):
    with urllib.request.urlopen(BASE + path, timeout=60) as r: return r.read(), r.status

def timed(label, fn):
    t = time.perf_counter(); value = fn(); print(f'{label}: {(time.perf_counter() - t) * 1000:.0f} ms'); return value

for _ in range(120):
    try:
        status = json.loads(raw('/api/host/startup')[0]); break
    except Exception: time.sleep(.5)
else: raise SystemExit('editor did not answer')
print('startup:', status)
print('projects root check:', [p.get('name') for p in call('GET', '/api/foundation/projects')['projects']] if isinstance(call('GET', '/api/foundation/projects'), dict) else call('GET', '/api/foundation/projects'))
print('handshake:', call('GET', '/api/foundation/handshake'))

index = timed('GET /api/library (first)', lambda: call('GET', '/api/library'))
timed('GET /api/library (cached)', lambda: call('GET', '/api/library'))
entries = index['entries']
print('library entries:', len(entries), 'diagnostics:', index.get('diagnostics'))
print('by pack:', dict(collections.Counter(e.get('pack') or e.get('packId') or e['id'].split('_')[0] for e in entries)))
print('entry keys:', sorted(entries[0].keys()))
print('by kind:', dict(collections.Counter(str(e.get('kind') or e.get('category')) for e in entries)))
thumb, code = timed('thumbnail', lambda: raw(f"/api/library/{entries[0]['id']}/thumbnail")); print('thumbnail bytes', len(thumb), code)

world = timed('build arena world via API', arena.build)
pid = world.p['id']; before = len(world.p['placements']); revision = world.p['revision']
print('revision', revision, 'placements', before, 'assets', len(world.p.get('assets', [])))

def command(kind):
    r = call('POST', '/api/foundation/commands', {'protocolVersion': 1, 'commandId': 'cmd-' + uuid.uuid4().hex, 'projectId': pid, 'expectedRevision': world.p['revision'], 'type': kind, 'operations': []})
    print(kind, 'accepted', r['result']['accepted'], [d['message'] for d in r['result']['diagnostics']][:2])
    world.p = r['snapshot']['project']
command('editor.undo'); print('after undo placements', len(world.p['placements']), 'rev', world.p['revision'])
command('editor.redo'); print('after redo placements', len(world.p['placements']), 'rev', world.p['revision'])

pkg = timed('publish', lambda: call('POST', f"/api/foundation/projects/{pid}/publish?revision={world.p['revision']}", {}))
print('package', pkg['id'], 'hash', pkg['hash'][:12], 'rules', pkg.get('rulesVersion'), 'schema', pkg.get('schemaVersion'))
pkg2 = timed('publish again (same revision)', lambda: call('POST', f"/api/foundation/projects/{pid}/publish?revision={world.p['revision']}", {}))
print('same package', pkg2['id'] == pkg['id'], 'same hash', pkg2['hash'] == pkg['hash'])

play = call('POST', f"/api/foundation/packages/{pkg['id']}/play", {})
sid = play['session']['id']; print('session', sid, 'rngState', play['session'].get('rngState'))
snap = lambda: call('GET', f'/api/foundation/sessions/{sid}')
try:
    urllib.request.urlopen(urllib.request.Request(f'{BASE}/api/host/play?sessionId={sid}', data=b'', method='POST'), timeout=30).read(); print('native play attached')
except Exception as e: print('native play attach failed', e)
t0 = snap()['worldTick']; started = time.perf_counter(); time.sleep(5); t1 = snap()['worldTick']; elapsed = time.perf_counter() - started
print(f'ticks in {elapsed:.2f} s: {t1 - t0} ({(t1 - t0) / elapsed:.2f} Hz, target 30)')
print('metrics in play:', json.loads(raw('/api/host/metrics')[0]))
(OUT / 'e2e-play.png').write_bytes(raw('/api/host/screenshot')[0])

call('POST', f'/api/foundation/sessions/{sid}/input', {'type': 'moveTo', 'x': 40, 'z': 40})
time.sleep(1)
saved = call('POST', f'/api/foundation/sessions/{sid}/save', {})
hero = saved['world']['actors'][0]; print('saved tick', saved['worldTick'], 'hero', round(hero['x'], 2), round(hero['z'], 2), 'saveKeys', sorted(saved.keys()))
time.sleep(1.5)
later = snap(); print('later tick', later['worldTick'], 'hero', round(later['world']['actors'][0]['x'], 2), round(later['world']['actors'][0]['z'], 2))
loaded = call('POST', f"/api/foundation/saves/{sid}/load?packageId={pkg['id']}", {})
after = loaded['session']; h2 = after['world']['actors'][0]
print('restored tick', after['worldTick'], 'hero', round(h2['x'], 2), round(h2['z'], 2), 'bag equal', after['world']['bag'] == saved['world']['bag'])
try:
    urllib.request.urlopen(urllib.request.Request(f'{BASE}/api/host/play?sessionId=', data=b'', method='POST'), timeout=30).read()
except Exception as e: print('detach', e)
call('POST', f'/api/foundation/sessions/{sid}/stop', {})

print('--- bot: quest + arena ---')
arena.bot(world)
print('metrics at end:', json.loads(raw('/api/host/metrics')[0]))
(OUT / 'e2e-editor.png').write_bytes(raw('/api/host/screenshot')[0])
