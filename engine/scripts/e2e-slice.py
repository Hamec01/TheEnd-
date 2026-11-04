"""End-to-end slice against a running editor: library -> world -> Undo -> Publish -> Play -> Save/Load -> quest and arena.
Run it through engine/run-e2e-slice.ps1, which starts the editor on an isolated projects folder. Exit 1 on any failure."""
import ctypes, ctypes.wintypes, importlib.util, json, math, subprocess, sys, time, urllib.request, uuid
from pathlib import Path

sys.stdout.reconfigure(encoding='utf-8')
OUT = Path(sys.argv[1]) if len(sys.argv) > 1 else Path.cwd()
EDITOR = int(sys.argv[2]) if len(sys.argv) > 2 else 0
NO_COMPOSER = len(sys.argv) > 3 and sys.argv[3] == 'no-composer'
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
problems = [d for d in index['diagnostics'] if d['code'] != 'library.pack_not_connected']
if NO_COMPOSER:
    expect(not index['entries'] and any(d['code'] == 'library.root_missing' for d in problems), 'without Composer the library is empty and says why')
else:
    expect(len(index['entries']) > 0 and not problems, f"library: {len(index['entries'])} entries, no problems")
    expect(len(raw(f"/api/library/{index['entries'][0]['id']}/thumbnail")) > 0, 'library thumbnail is served')


def window_handles(process):
    """Viewport child window of the editor process, found by process id. Other windows are never touched."""
    user32 = ctypes.windll.user32
    user32.GetWindowThreadProcessId.argtypes = [ctypes.c_void_p, ctypes.POINTER(ctypes.c_ulong)]
    user32.PostMessageW.argtypes = [ctypes.c_void_p, ctypes.c_uint, ctypes.c_size_t, ctypes.c_ssize_t]
    user32.IsWindowVisible.argtypes = [ctypes.c_void_p]
    user32.GetClientRect.argtypes = [ctypes.c_void_p, ctypes.POINTER(ctypes.wintypes.RECT)]
    user32.GetClassNameW.argtypes = [ctypes.c_void_p, ctypes.c_wchar_p, ctypes.c_int]
    callback = ctypes.WINFUNCTYPE(ctypes.c_bool, ctypes.c_void_p, ctypes.c_void_p)
    tops, found = [], []
    def on_top(hwnd, _):
        owner = ctypes.c_ulong()
        user32.GetWindowThreadProcessId(hwnd, ctypes.byref(owner))
        if owner.value == process and user32.IsWindowVisible(hwnd): tops.append(hwnd)
        return True
    user32.EnumWindows(callback(on_top), None)
    def on_child(hwnd, _):
        rect, name = ctypes.wintypes.RECT(), ctypes.create_unicode_buffer(128)
        user32.GetClientRect(hwnd, ctypes.byref(rect)); user32.GetClassNameW(hwnd, name, 128)
        if name.value == 'Static' and rect.right > 600 and rect.bottom > 400 and user32.IsWindowVisible(hwnd): found.append(hwnd)
        return True
    for top in tops: user32.EnumChildWindows(top, callback(on_child), None)
    return found[0] if found else None


def click(hwnd, x, y):
    user32 = ctypes.windll.user32
    spot = (y << 16) | x
    user32.PostMessageW(hwnd, 0x0200, 0, spot); time.sleep(.2)
    user32.PostMessageW(hwnd, 0x0201, 1, spot); time.sleep(.05)
    user32.PostMessageW(hwnd, 0x0202, 0, spot); time.sleep(.7)


def control(name, action='invoke'):
    script = Path(__file__).with_name('ui-control.ps1')
    done = subprocess.run(['powershell', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', str(script), '-EditorPid', str(EDITOR), '-Name', name, '-Do', action], capture_output=True, text=True, encoding='utf-8', errors='replace')
    return done.stdout.strip()


# The real window, driven by window messages and UI Automation of this process only.
if EDITOR and not NO_COMPOSER:
    home = call('GET', '/api/foundation/projects')[0]['id']
    opened = lambda: call('GET', f'/api/foundation/projects/{home}')
    plain = next(e for e in index['entries'] if e['category'] == 'environment')
    for _ in range(40):
        if json.loads(raw('/api/host/metrics'))['frames'] > 0: break
        time.sleep(.25)
    before = opened()['project']
    urllib.request.urlopen(urllib.request.Request(f"{BASE}/api/host/brush?entryId={plain['id']}", data=b'', method='POST'), timeout=60).read()
    time.sleep(.5)
    expect(opened()['project']['revision'] == before['revision'], 'choosing an asset for the brush changes nothing in the project')
    view = window_handles(EDITOR)
    expect(view is not None, 'viewport window found by process id')
    if view:
        click(view, 500, 300)
        stamped = opened()['project']
        expect(stamped['revision'] == before['revision'] + 1 and len(stamped['placements']) == len(before['placements']) + 1 and len(stamped['prefabs']) == len(before['prefabs']) + 1,
               'first stamp brings its prefab in one revision')
        undone = call('POST', '/api/foundation/commands', {'protocolVersion': 1, 'commandId': 'cmd-' + uuid.uuid4().hex, 'projectId': home, 'expectedRevision': stamped['revision'], 'type': 'editor.undo', 'operations': []})['snapshot']['project']
        expect(len(undone['placements']) == len(before['placements']) and len(undone['prefabs']) == len(before['prefabs']), 'one Undo removes the stamp and its prefab')
        time.sleep(2.5)
        click(view, 520, 320)
        again = opened()['project']
        expect(len(again['placements']) == len(before['placements']) + 1, 'the same brush stamps again after Undo')
        ctypes.windll.user32.PostMessageW(view, 0x0100, 0x1B, 0); time.sleep(.3)
    saves_before = len(call('GET', '/api/foundation/saves'))
    expect(control('Играть (F5)') == 'ok', 'panel button starts Play')
    for _ in range(40):
        if control('Сохранить игру', 'enabled') == 'true': break
        time.sleep(.25)
    time.sleep(1)
    expect(control('Сохранить игру') == 'ok', 'panel button saves the game')
    time.sleep(.5)
    expect(len(call('GET', '/api/foundation/saves')) == saves_before + 1, 'the save reaches the disk')
    expect(control('Стоп (Shift') == 'ok' and control('Сохранить игру', 'enabled') == 'false', 'panel button stops Play')
    expect(control('Загрузить') == 'ok', 'panel button loads the save')
    for _ in range(40):
        if control('Стоп (Shift', 'enabled') == 'true': break
        time.sleep(.25)
    expect(control('Стоп (Shift', 'enabled') == 'true' and json.loads(raw('/api/host/metrics'))['error'] is None, 'Play runs again from the save')
    frame = raw('/api/host/screenshot'); (OUT / 'e2e-loaded.png').write_bytes(frame)
    expect(control('Стоп (Shift') == 'ok', 'panel button stops the loaded game')

world = arena.build()
pid = world.p['id']; placed = len(world.p['placements'])


def command(kind):
    r = call('POST', '/api/foundation/commands', {'protocolVersion': 1, 'commandId': 'cmd-' + uuid.uuid4().hex, 'projectId': pid,
                                                  'expectedRevision': world.p['revision'], 'type': kind, 'operations': []})
    world.p = r['snapshot']['project']
    return r['result']['accepted']


expect(command('editor.undo') and len(world.p['placements']) == placed - 1, 'undo removes the last placement')
expect(command('editor.redo') and len(world.p['placements']) == placed, 'redo restores it')

# Characters assembled from the modular Composer pack: looks shared by everyone, gear that shows on the character.
if not NO_COMPOSER:
    gear = {'item_training_sword': 'weapons_2', 'item_arena_blade': 'axes_fantasy_0', 'item_leather_jerkin': 'clothes_5'}
    world.edit(*[arena.op('character.upsert', character={**c, 'motionSet': 'look:ranger' if c['role'] == 'player' else 'look:viking'}) for c in world.p['characters'] if c.get('motionSet')],
               *[arena.op('item.upsert', item={**i, 'visualModuleId': gear[i['id']]}) for i in world.p['items'] if i['id'] in gear],
               arena.op('gameplay.set', gameplay={**world.p['gameplay'], 'startingItemIds': [*world.p['gameplay']['startingItemIds'], 'item_arena_blade', 'item_leather_jerkin']}))

publish =f"/api/foundation/projects/{pid}/publish?revision={world.p['revision']}"
package = call('POST', publish, {})
if not NO_COMPOSER:
    paths = {f['path'] for f in package['rigFiles']}
    expect({'chibi-rig-v1/manifest.json', 'chibi-rig-v1/looks/ranger.png', 'chibi-rig-v1/looks/viking.png', 'chibi-rig-v1/animations-adult.json', 'chibi-tokens-v1/axes_fantasy.png'} <= paths, f'package carries the modular chibi: {len(paths)} files')
expect(call('POST', publish, {})['hash'] == package['hash'], 'second publish returns the same package')

sid = call('POST', f"/api/foundation/packages/{package['id']}/play", {})['session']['id']
urllib.request.urlopen(urllib.request.Request(f'{BASE}/api/host/play?sessionId={sid}', data=b'', method='POST'), timeout=30).read()
snap = lambda: call('GET', f'/api/foundation/sessions/{sid}')
first = snap()['worldTick']; started = time.perf_counter(); time.sleep(5)
rate = (snap()['worldTick'] - first) / (time.perf_counter() - started)
expect(25 <= rate <= 35, f'simulation ticks at {rate:.1f} Hz (target 30)')
metrics = json.loads(raw('/api/host/metrics'))
expect(metrics['error'] is None and metrics['sprites'] > 0, f"viewport draws {metrics['sprites']} sprites, frame CPU p50 {metrics['cpuP50Ms']:.2f} / p95 {metrics['cpuP95Ms']:.2f} / p99 {metrics['cpuP99Ms']:.2f} ms")
frame = raw('/api/host/screenshot'); (OUT / 'e2e-play.png').write_bytes(frame)
expect(len(frame) > 1000, 'viewport frame captured')
if not NO_COMPOSER:
    def wear(kind, item, name):
        call('POST', f'/api/foundation/sessions/{sid}/input', {'type': kind, 'itemId': item})
        time.sleep(.6)
        (OUT / f'e2e-{name}.png').write_bytes(raw('/api/host/screenshot'))
        return snap()['world']
    expect(wear('equip', 'item_arena_blade', 'axe')['equippedWeaponId'] == 'item_arena_blade', 'another weapon equipped in Play')
    # The starting armor is equipped automatically, so the visible change is taking it off and putting it back.
    expect(wear('unequip', 'item_leather_jerkin', 'no-armor').get('equippedArmorId') is None, 'clothes taken off in Play')
    expect(wear('equip', 'item_leather_jerkin', 'clothes')['equippedArmorId'] == 'item_leather_jerkin', 'clothes equipped in Play')
    expect(wear('unequip', 'item_arena_blade', 'unarmed').get('equippedWeaponId') is None, 'weapon taken off in Play')
    position = snap()['world']['actors'][0]
    expect(json.loads(raw('/api/host/metrics'))['error'] is None and abs(position['x'] - snap()['world']['actors'][0]['x']) < 1e-6, 'gear changes leave the viewport healthy and the hero in place')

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

# Crowd of assembled chibi on screen: frame cost of the real drawing. A measurement, not a pass mark.
if not NO_COMPOSER:
    for count in (50, 250):
        crowd = arena.World(f'Толпа {count}', 200, 200)
        hero = {'id': 'crowd_hero', 'name': 'Герой', 'role': 'player', 'maxHp': 100000, 'armor': 0, 'moveSpeed': 5, 'aggroRadius': 0, 'rewardGold': 0, 'rewardXp': 0, 'motionSet': 'look:ranger',
                'attack': {'damage': 1, 'range': 1.2, 'arcDegrees': 90, 'windupMs': 200, 'activeMs': 100, 'recoveryMs': 400}}
        villager = {**hero, 'id': 'crowd_villager', 'name': 'Крестьянин', 'role': 'neutral', 'motionSet': 'look:citizen'}
        bandit = {**hero, 'id': 'crowd_bandit', 'name': 'Разбойник', 'role': 'hostile', 'aggroRadius': 40, 'moveSpeed': 2, 'motionSet': 'look:viking'}
        crowd.edit(arena.op('character.upsert', character=hero), arena.op('character.upsert', character=villager), arena.op('character.upsert', character=bandit),
                   arena.op('gameplay.set', gameplay={'playerCharacterId': 'crowd_hero', 'startingGold': 0, 'startingItemIds': []}))
        art = call('POST', f"/api/foundation/projects/{crowd.p['id']}/marker-asset?kind=npc", {})
        crowd.edit(arena.op('object.place', placement={'id': 'spawn', 'assetId': art['id'], 'spaceId': 'world-main', 'x': 100, 'z': 100, 'width': 1, 'height': 1, 'rotation': 0, 'kind': 'spawn'}),
                   *[arena.op('object.place', placement={'id': f'npc-{i}', 'assetId': art['id'], 'spaceId': 'world-main', 'x': 100 + math.cos(i * 2.4) * (1.2 + math.sqrt(i) * .45), 'z': 100 + math.sin(i * 2.4) * (1.2 + math.sqrt(i) * .45),
                       'width': 1, 'height': 1, 'rotation': 0, 'kind': 'npc', 'overrides': {'links': {'definitionId': 'crowd_bandit' if i % 2 else 'crowd_villager'}}}) for i in range(count)])
        built = call('POST', f"/api/foundation/projects/{crowd.p['id']}/publish?revision={crowd.p['revision']}", {})
        session = call('POST', f"/api/foundation/packages/{built['id']}/play", {})['session']['id']
        urllib.request.urlopen(urllib.request.Request(f'{BASE}/api/host/play?sessionId={session}', data=b'', method='POST'), timeout=30).read()
        time.sleep(14)
        m = json.loads(raw('/api/host/metrics'))
        print(f"INFO crowd of {count} assembled chibi on screen: frame CPU p50 {m['cpuP50Ms']:.2f} / p95 {m['cpuP95Ms']:.2f} / p99 {m['cpuP99Ms']:.2f} ms, {m['drawCalls']} draw calls")
        (OUT / f'e2e-crowd-{count}.png').write_bytes(raw('/api/host/screenshot'))
        call('POST', f'/api/foundation/sessions/{session}/stop', {})

print(f'{len(failures)} failures' if failures else 'End-to-end slice passed.')
sys.exit(1 if failures else 0)
