"""P0-008: an author's and a player's way through the real editor, with the editor really closed and reopened between phases.
Run through engine/run-p0-008.ps1. Usage: p0-008-slice.py <author|reopen|load> <work folder> <editor pid>
All IDs are random per run, so a rule that only works for a known name cannot pass."""
import hashlib, json, os, secrets, sys, time, urllib.error, urllib.request, uuid
from pathlib import Path

import editor_window as window

sys.stdout.reconfigure(encoding='utf-8')
phase, WORK, EDITOR = sys.argv[1], Path(sys.argv[2]), int(sys.argv[3])
BASE = 'http://127.0.0.1:5388'
STATE = WORK / 'state.json'
ROOT = Path(os.environ['THEEND_PROJECTS_ROOT'])
state = json.loads(STATE.read_text(encoding='utf-8')) if STATE.exists() else {}
failures = []


def step(number, ok, text):
    print(f"{'PASS' if ok else 'FAIL'} [{number}] {text}", flush=True)
    if not ok: failures.append(text)


def raw(path):
    with urllib.request.urlopen(BASE + path, timeout=120) as r: return r.read()


def call(method, path, body=None):
    data = None if body is None else json.dumps(body).encode()
    request = urllib.request.Request(BASE + path, data=data, method=method, headers={'Content-Type': 'application/json'})
    try:
        with urllib.request.urlopen(request, timeout=120) as r: return json.loads(r.read())
    except urllib.error.HTTPError as e: raise SystemExit(f'{method} {path}: {e.code} {e.read().decode()}')


def op(kind, **fields): return {'type': kind, 'name': None, 'width': None, 'depth': None, 'assetId': None, **fields}


def edit(project_id, *operations):
    current = call('GET', f'/api/foundation/projects/{project_id}')['project']
    reply = call('POST', '/api/foundation/commands', {'protocolVersion': 1, 'commandId': 'cmd-' + uuid.uuid4().hex, 'projectId': project_id, 'expectedRevision': current['revision'], 'type': 'editor.batch', 'operations': list(operations)})
    if not reply['result']['accepted']: raise SystemExit('rejected: ' + str(reply['result']['diagnostics']))
    return reply['snapshot']['project']


def wait_until(check, seconds=30, every=.2):
    end = time.time() + seconds
    while time.time() < end:
        value = check()
        if value: return value
        time.sleep(every)
    return check()


def project_file(project_id): return ROOT / project_id / 'project.json'
def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest()
def shot(name): (WORK / f'{phase}-{name}.png').write_bytes(raw('/api/host/screenshot'))
def save_state(): STATE.write_text(json.dumps(state, ensure_ascii=False, indent=1), encoding='utf-8')
def metrics(): return json.loads(raw('/api/host/metrics'))


status = None
for _ in range(240):
    try:
        status = json.loads(raw('/api/host/startup'))
        if status['ready']: break
    except OSError: pass
    time.sleep(.25)
if not status or not status['ready']: raise SystemExit('editor did not start')
wait_until(lambda: metrics()['adapter'] != 'not-initialized' or window.viewport(EDITOR), 30)
view = window.viewport(EDITOR)
if not view: raise SystemExit('viewport not found')


if phase == 'author':
    tag = secrets.token_hex(4)
    ids = {'hero': f'hero-{tag}', 'npc': f'npc-{tag}', 'npc_placement': f'placed-{tag}', 'quest': f'errand-{tag}', 'zone': f'place-{tag}', 'flag': f'done-{tag}', 'house': f'house-{tag}'}
    names = {'project': f'Срез {tag}', 'npc': f'Сосед {tag}', 'quest': f'Поручение {tag}'}

    # 1. Create a project with the panel button.
    before = {p['id'] for p in call('GET', '/api/foundation/projects')}
    pressed = window.control(EDITOR, 'Создать')
    created = wait_until(lambda: [p for p in call('GET', '/api/foundation/projects') if p['id'] not in before], 15)
    step(1, pressed == 'ok' and len(created) == 1, f'project created with the panel button: {created[0]["name"] if created else "-"}')
    pid = created[0]['id']
    edit(pid, op('project.rename', name=names['project']))
    wait_until(lambda: names['project'] in window.title(EDITOR), 10)
    step(1, names['project'] in window.title(EDITOR), f'the window shows the renamed project: {window.title(EDITOR)}')

    # 2. A Composer asset, placed by brush in the real map, then given properties.
    entries = call('GET', '/api/library')['entries']
    asset = next(e for e in entries if e['category'] == 'building')
    urllib.request.urlopen(urllib.request.Request(f"{BASE}/api/host/brush?entryId={asset['id']}", data=b'', method='POST'), timeout=60).read()
    time.sleep(.5)
    revision = call('GET', f'/api/foundation/projects/{pid}')['project']['revision']
    step(2, revision == 1, 'choosing the Composer asset changes nothing yet')
    window.click(view, 500, 300)
    placed = wait_until(lambda: call('GET', f'/api/foundation/projects/{pid}')['project']['placements'], 10)
    step(2, len(placed) == 1 and placed[0].get('prefabId'), f"placed in the map: {asset['id']} with its prefab")
    window.key(view, 0x1B)
    moved = {**placed[0], 'x': 40, 'z': 44, 'name': 'Дом у дороги', 'id': placed[0]['id']}
    project = edit(pid, op('object.transform', placement=moved))
    step(2, project['placements'][0]['name'] == 'Дом у дороги' and project['placements'][0]['x'] == 40, 'its position and name changed by command')
    ids['house'] = placed[0]['id']

    # 3-4. Hero, NPC and a weapon are made in the native panels, like an author would.
    now = lambda: call('GET', f'/api/foundation/projects/{pid}')['project']
    press = lambda name: window.control(EDITOR, name)
    fill = lambda name, value: window.control(EDITOR, name, 'set', value)
    pick = lambda name, value: window.control(EDITOR, name, 'select', value)
    settled = lambda check: wait_until(check, 8)

    step(3, press('＋ Оружие') == 'ok' and settled(lambda: now()['items']), 'weapon created with the panel button')
    blade = now()['items'][0]['id']
    step(3, fill('Название', 'Меч автора') == 'ok' and pick('Модель', 'Меч') == 'ok' and press('Сохранить предмет') == 'ok', 'weapon named and given a model in the panel')
    item = settled(lambda: (lambda i: i if i['name'] == 'Меч автора' and i.get('visualModuleId') else None)(now()['items'][0]))
    step(3, bool(item), f"the panel saved it: {item and item.get('visualModuleId')}")
    time.sleep(.5); window.capture(EDITOR, WORK / 'author-items.bmp')

    step(3, press('＋ Новый персонаж') == 'ok' and settled(lambda: now()['characters']), 'character created with the panel button')
    hero_id = now()['characters'][0]['id']
    step(3, fill('Имя', 'Герой автора') == 'ok' and pick('Вид', 'Следопыт') == 'ok' and fill('Скорость', '6') == 'ok' and press('Сохранить персонажа') == 'ok', 'hero named and given a look in the panel')
    saved_hero = settled(lambda: (lambda c: c if c['name'] == 'Герой автора' else None)(now()['characters'][0]))
    step(3, bool(saved_hero) and saved_hero['motionSet'] == 'look:ranger' and saved_hero['moveSpeed'] == 6, 'look and speed reached the project')
    step(3, press('Сделать героем') == 'ok' and settled(lambda: (now().get('gameplay') or {}).get('playerCharacterId') == hero_id), 'made the hero with one button')
    step(3, press('Поставить точку появления') == 'ok', 'spawn brush started from the panel')
    time.sleep(.5); window.click(view, 560, 330); time.sleep(.5); window.key(view, 0x1B)
    spawn = settled(lambda: [x for x in now()['placements'] if x['kind'] == 'spawn'])
    step(3, len(spawn) == 1, 'spawn point placed by a click in the map')

    step(4, press('＋ Новый персонаж') == 'ok' and settled(lambda: len(now()['characters']) == 2), 'second character created')
    npc_id = next(c['id'] for c in now()['characters'] if c['id'] != hero_id)
    time.sleep(.5)
    # The promise of the panel: typing survives edits elsewhere, and choosing another entry saves it.
    fill('Имя', names['npc'])
    edit(pid, op('world.resize', width=256, depth=257))
    time.sleep(3.5)
    step(4, window.control(EDITOR, 'Имя', 'get') == names['npc'], 'unsaved typing survives an edit elsewhere')
    pick('Персонажи: список', 'Герой автора')
    step(4, settled(lambda: next(c for c in now()['characters'] if c['id'] == npc_id)['name'] == names['npc']), 'choosing another entry saves the draft')
    pick('Персонажи: список', names['npc'])
    time.sleep(.5)
    step(4, pick('Вид', 'Житель') == 'ok' and fill('Реплика без квеста', 'Сходи за мост.') == 'ok' and press('Сохранить персонажа') == 'ok', 'NPC look and line set in the panel')
    settled(lambda: next(c for c in now()['characters'] if c['id'] == npc_id).get('motionSet') == 'look:citizen')
    time.sleep(.5); window.capture(EDITOR, WORK / 'author-panels.bmp')
    step(4, press('Поставить на карту') == 'ok', 'NPC brush started from the panel')
    time.sleep(.5); window.click(view, 600, 330); time.sleep(.3); window.click(view, 640, 360); time.sleep(.5); window.key(view, 0x1B)
    copies = settled(lambda: (lambda found: found if len(found) == 2 else None)([x for x in now()['placements'] if x['kind'] == 'npc']))
    step(4, bool(copies) and all(x['overrides']['links']['definitionId'] == npc_id for x in copies), 'two clicks stand two copies of one definition on the map')
    ids.update(hero=hero_id, npc=npc_id, npc_placement=copies[0]['id'])

    # Exact positions and the quest with its zone. The quest and zone panels exist; the slice keeps them as commands for now.
    art = {'id': copies[0]['assetId']}
    project = edit(pid,
        op('object.transform', placement={**spawn[0], 'x': 58, 'z': 30}),
        op('object.transform', placement={**copies[0], 'x': 60, 'z': 30, 'name': names['npc']}),
        op('object.remove', placementId=copies[1]['id']),
        op('gameplay.set', gameplay={**now()['gameplay'], 'startingGold': 5, 'startingItemIds': [blade]}),
        op('zone.upsert', zone={'id': ids['zone'], 'name': 'За границей', 'type': 'location', 'shape': 'circle', 'x': 70, 'z': 30, 'radius': 3, 'requiresDiscovery': True}),
        op('quest.upsert', quest={'id': ids['quest'], 'name': names['quest'], 'giverCharacterId': ids['npc'], 'offerText': 'Сходи.', 'progressText': 'Ждёт.', 'completeText': 'Спасибо.', 'rewardGold': 25, 'rewardXp': 10, 'rewardFlags': [ids['flag']],
            'steps': [{'id': 'go', 'title': 'Дойти', 'objectives': [{'id': 'reach', 'type': 'enterZone', 'targetId': ids['zone'], 'count': 1, 'text': 'Дойти до места'}]}]}),
        )
    diagnostics = call('GET', f'/api/foundation/projects/{pid}/gameplay-diagnostics')
    step(3, next(c for c in project['characters'] if c['id'] == ids['hero'])['motionSet'] == 'look:ranger', 'hero has a Composer look')
    step(4, not diagnostics['errors'], f"NPC {ids['npc_placement']} and its quest pass the checks: {[d['message'] for d in diagnostics['errors']]}")

    # 5. Save with the toolbar button; the next phase runs in a new process.
    time.sleep(3)
    saved = window.control(EDITOR, 'Сохранить')
    time.sleep(1)
    current = call('GET', f'/api/foundation/projects/{pid}')
    step(5, saved == 'ok' and current['canUndo'], 'saved with the toolbar button')
    state.update(project=pid, ids=ids, names=names, revision=current['project']['revision'], sha=sha(project_file(pid)), document=current['project'])
    save_state()
    shot('authored')

elif phase == 'reopen':
    pid, ids = state['project'], state['ids']
    # 5. Reopened by a new process: nothing lost, nothing rewritten.
    wait_until(lambda: state['names']['project'] in window.title(EDITOR), 15)
    step(5, state['names']['project'] in window.title(EDITOR), f'the new editor opened the same project: {window.title(EDITOR)}')
    reopened = call('GET', f'/api/foundation/projects/{pid}')
    step(5, json.dumps(reopened['project'], sort_keys=True) == json.dumps(state['document'], sort_keys=True), 'project after reopen is identical')
    step(5, sha(project_file(pid)) == state['sha'], 'opening did not rewrite the file')
    step(5, reopened['canUndo'], 'Undo history survived the restart')

    # 6. Publish and Play with the panel button.
    saves_before = {s['id'] for s in call('GET', '/api/foundation/saves')}
    step(6, window.control(EDITOR, 'Играть (F5)') == 'ok', 'Play started with the panel button')
    wait_until(lambda: window.control(EDITOR, 'Сохранить игру', 'enabled') == 'true', 30, .5)
    step(6, window.control(EDITOR, 'Сохранить игру') == 'ok', 'save button is available in Play')
    sid = wait_until(lambda: next((s['id'] for s in call('GET', '/api/foundation/saves') if s['id'] not in saves_before), None), 10)
    snap = lambda: call('GET', f'/api/foundation/sessions/{sid}')
    hero = lambda: snap()['world']['actors'][0]
    start = hero()
    step(6, abs(start['x'] - 58) < .5 and abs(start['z'] - 30) < .5, f"hero is at the authored spawn: {start['x']:.1f}, {start['z']:.1f}")
    shot('play')

    width, height = window.size(view)
    scale = height / 18
    def on_screen(x, z):
        me = hero()
        return int(width / 2 + (x - me['x']) * scale), int(height / 2 + (z - me['z']) * scale)

    # 8a. Right click on the NPC: walk over and talk, the quest starts by rules from data.
    window.right_click(view, *on_screen(60, 30 - .8))
    quests = wait_until(lambda: snap()['world'].get('quests'), 10)
    step(8, bool(quests) and quests[0]['questId'] == ids['quest'] and quests[0]['status'] == 'active', f"talking to {ids['npc_placement']} starts the quest")

    # 7. Right click across the chunk border; the step stays even over the seam.
    time.sleep(.5)
    window.right_click(view, *on_screen(70, 30))
    chunks = set(); path = []
    end = time.time() + 12
    while time.time() < end:
        me = hero()
        path.append(me['x']); chunks.add(int(me['x'] // 64))
        if me['x'] > 69: break
        time.sleep(.05)
    jumps = [b - a for a, b in zip(path, path[1:])]
    step(7, chunks == {0, 1}, f'hero crossed from chunk 0 to chunk 1, ending at x {path[-1]:.1f}')
    step(7, max(jumps, default=9) < 1.5 and min(jumps, default=-9) > -.01, f'no jump at the border: largest step between samples {max(jumps, default=0):.2f} m')

    # 8b. The zone over there completes the quest: reward, flag, discovery.
    world = wait_until(lambda: (lambda w: w if w['quests'] and w['quests'][0]['status'] == 'completed' else None)(snap()['world']), 8)
    step(8, bool(world), 'entering the zone completes the quest')
    if world:
        step(8, world['gold'] == 30 and ids['flag'] in world['flags'] and ids['zone'] in world['discoveredZoneIds'], f"rules gave gold {world['gold']}, the flag and the discovery")
    shot('crossed')

    # 9. Save progress, close the game.
    time.sleep(.5)
    step(9, window.control(EDITOR, 'Сохранить игру') == 'ok', 'progress saved with the panel button')
    time.sleep(.5)
    file = ROOT / 'saves' / f'{sid}.json'
    saved = json.loads(file.read_text(encoding='utf-8-sig'))
    state.update(session=sid, saved={'tick': saved['worldTick'], 'x': saved['world']['actors'][0]['x'], 'z': saved['world']['actors'][0]['z'], 'gold': saved['world']['gold'], 'flags': saved['world']['flags'],
                                     'quests': saved['world']['quests'], 'bag': saved['world']['bag'], 'weapon': saved['world'].get('equippedWeaponId'), 'discovered': saved['world']['discoveredZoneIds']}, package=saved['packageId'])
    step(9, saved['world']['actors'][0]['x'] > 64 and saved['packageId'].startswith('package-'), 'the save is beyond the border, tied to its package')
    step(10, sha(project_file(pid)) == state['sha'], 'playing and saving did not touch the authored project')
    step(9, window.control(EDITOR, 'Стоп (Shift') == 'ok', 'game stopped')
    save_state()

elif phase == 'load':
    pid, ids, saved = state['project'], state['ids'], state['saved']
    time.sleep(1)
    # 9. A new process loads the save with the panel button.
    wait_until(lambda: state['names']['project'] in window.title(EDITOR), 15)
    step(9, window.control(EDITOR, 'Загрузить') == 'ok', 'load pressed in a new editor')
    wait_until(lambda: window.control(EDITOR, 'Стоп (Shift', 'enabled') == 'true', 30, .5)
    sid = state['session']
    session = call('GET', f'/api/foundation/sessions/{sid}')
    world = session['world']; me = world['actors'][0]
    step(9, session['packageId'] == state['package'], 'loaded on the same package')
    step(9, session['worldTick'] >= saved['tick'] and abs(me['x'] - saved['x']) < .01 and abs(me['z'] - saved['z']) < .01, f"hero is at the saved spot: {me['x']:.2f}, {me['z']:.2f}")
    step(9, world['gold'] == saved['gold'] and world['flags'] == saved['flags'] and world['quests'] == saved['quests'] and world['bag'] == saved['bag'] and world.get('equippedWeaponId') == saved['weapon'] and world['discoveredZoneIds'] == saved['discovered'],
         'gold, flags, quests, bag, weapon and discoveries are intact')
    shot('loaded')
    # The loaded world is alive: the hero walks back over the border.
    width, height = window.size(view); scale = height / 18
    window.right_click(view, int(width / 2 - 10 * scale), int(height / 2))
    back = wait_until(lambda: (lambda x: x if x < 64 else None)(call('GET', f'/api/foundation/sessions/{sid}')['world']['actors'][0]['x']), 10)
    step(9, bool(back), f'the loaded world runs: hero walked back to chunk 0, x {back or 0:.1f}')
    step(9, window.control(EDITOR, 'Стоп (Shift') == 'ok', 'game stopped')
    step(10, sha(project_file(pid)) == state['sha'], 'authored project is still byte for byte what the author saved')

print(f'{phase}: {len(failures)} failures' if failures else f'{phase}: passed')
sys.exit(1 if failures else 0)
