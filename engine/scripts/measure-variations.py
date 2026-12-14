"""Variations under load in the real window: 2000 objects that are all variants of one house template and 250 NPCs with their own
character variant, all near the hero, then Play. Reports the game frame the editor measures itself (CPU p50/p95/p99, sprites, draw calls).
Run through engine/run-variations.ps1 on an isolated folder. Measures, does not judge.
Usage: measure-variations.py <work folder> <editor pid>"""
import json, sys, time, urllib.request, uuid
from pathlib import Path

import editor_window as window

sys.stdout.reconfigure(encoding='utf-8')
WORK, EDITOR = Path(sys.argv[1]), int(sys.argv[2])
BASE = 'http://127.0.0.1:5388'
NPCS, HOUSES = 250, 1000


def call(method, path, body=None):
    data = json.dumps(body).encode() if body is not None else (b'' if method == 'POST' else None)
    request = urllib.request.Request(BASE + path, data=data, method=method, headers={'Content-Type': 'application/json'})
    with urllib.request.urlopen(request, timeout=600) as r: return json.loads(r.read() or b'null')


def wait(check, seconds=60, every=.2):
    end = time.time() + seconds
    while time.time() < end:
        value = check()
        if value: return value
        time.sleep(every)
    return check()


def op(**fields): return {'name': None, 'width': None, 'depth': None, 'assetId': None, **fields}
def edit(*operations):
    reply = call('POST', '/api/foundation/commands', {'protocolVersion': 1, 'commandId': 'cmd-' + uuid.uuid4().hex, 'projectId': pid, 'expectedRevision': doc()['revision'], 'type': 'editor.batch', 'operations': list(operations)})
    if not reply['result']['accepted']: raise SystemExit('refused: ' + json.dumps(reply['result']['diagnostics'], ensure_ascii=False))
def frame(): m = call('GET', '/api/host/metrics'); return {'p50': round(m['cpuP50Ms'], 2), 'p95': round(m['cpuP95Ms'], 2), 'p99': round(m['cpuP99Ms'], 2), 'frames': m['frames'], 'sprites': m['sprites'], 'drawCalls': m['drawCalls'], 'error': m['error']}


wait(lambda: call('GET', '/api/host/startup').get('ready'), 120, .5)
view = wait(lambda: window.viewport(EDITOR), 60, .5)
time.sleep(1)
pid = call('GET', '/api/foundation/projects')[0]['id']
doc = lambda: call('GET', f'/api/foundation/projects/{pid}')['project']
edit(op(type='world.resize', width=512, depth=512))
# Two pictures from the library join the project as a person would add them: a brush click each.
width, height = window.size(view)
for entry in ('village_v1_rain_barrel', 'nature_v1_elm'):
    urllib.request.urlopen(urllib.request.Request(f'{BASE}/api/host/brush?entryId={entry}', data=b'', method='POST'), timeout=60).read(); time.sleep(1)
    window.click(view, width // 2, height // 2); window.key(view, 0x1B); time.sleep(.6)
wait(lambda: len({p['assetId'] for p in doc()['placements']}) >= 2, 15)
seeds = doc()['placements']; art = sorted({p['assetId'] for p in seeds})
edit(*[op(type='object.remove', placementId=p['id']) for p in seeds])
looks = [s for s in ('knight', 'ranger', 'mage', 'paladin', 'scout', 'trader', 'viking', 'citizen')]
def part(pid_, asset, x, tags, requires): return {'id': pid_, 'name': pid_, 'weight': 1, 'assetId': asset, 'x': x, 'z': 0, 'width': 2, 'height': 2.5, 'tags': tags, 'requires': requires}
house = {'id': 'house', 'name': 'Дом', 'kind': 'object', 'revision': 1, 'slots': [
    {'id': 'wall', 'name': 'Стена', 'optional': False, 'parts': [part('stone', art[0], 0, ['stone'], []), part('wood', art[1], 0, ['wood'], [])]},
    {'id': 'door', 'name': 'Дверь', 'optional': False, 'parts': [part('iron', art[1], .8, [], ['stone']), part('plank', art[0], .8, [], ['wood'])]}],
    'palettes': [{'id': f'p{i}', 'name': f'p{i}', 'weight': 1, 'tint': f'#{200 + i * 7:02x}{220 - i * 5:02x}{180 + i * 9:02x}'} for i in range(8)]}
person = {'id': 'villager', 'name': 'Житель', 'kind': 'character', 'revision': 1, 'palettes': [], 'slots': [
    {'id': 'look', 'name': 'Образ', 'optional': False, 'parts': [{'id': l, 'name': l, 'weight': 1, 'look': 'look:' + l, 'tags': [], 'requires': []} for l in looks]}]}
edit(op(type='variation.upsert', variationTemplate=house), op(type='variation.upsert', variationTemplate=person))
side = 32
clock = time.perf_counter()
edit(*[op(type='variation.place', variationInstance={'id': f'house-{i}', 'templateId': 'house', 'seed': (i * 2654435761) % 4294967295, 'generatorVersion': 1, 'x': 216 + i % side * 2.5, 'z': 216 + i // side * 2.5}) for i in range(HOUSES)])
report = {'houses': HOUSES, 'objects': sum(1 for p in doc()['placements'] if p.get('variationInstanceId')), 'placeSeconds': round(time.perf_counter() - clock, 2)}
attack = {'damage': 1, 'range': 1.2, 'arcDegrees': 90, 'windupMs': 200, 'activeMs': 100, 'recoveryMs': 400}
def person_def(i): return {'id': f'npc_{i}', 'name': f'Житель {i}', 'role': 'neutral', 'maxHp': 10, 'armor': 0, 'moveSpeed': 2, 'aggroRadius': 0, 'rewardGold': 0, 'rewardXp': 0, 'attack': attack, 'variationInstanceId': f'look-{i}'}
spawn_at = (256, 256)
edit(*[op(type='variation.place', variationInstance={'id': f'look-{i}', 'templateId': 'villager', 'seed': i * 7919 + 1, 'generatorVersion': 1}) for i in range(NPCS)],
     *[op(type='character.upsert', character=person_def(i)) for i in range(NPCS)],
     op(type='character.upsert', character={'id': 'hero', 'name': 'Герой', 'role': 'player', 'maxHp': 100, 'armor': 0, 'moveSpeed': 6, 'aggroRadius': 0, 'rewardGold': 0, 'rewardXp': 0, 'attack': attack, 'motionSet': 'look:knight'}),
     *[op(type='object.place', placement={'id': f'npc-at-{i}', 'assetId': art[0], 'spaceId': 'world-main', 'x': spawn_at[0] - 12 + i % 16 * 1.6, 'z': spawn_at[1] - 12 + i // 16 * 1.6, 'width': 1, 'height': 1, 'rotation': 0, 'kind': 'npc', 'overrides': {'links': {'definitionId': f'npc_{i}'}}}) for i in range(NPCS)],
     op(type='object.place', placement={'id': 'spawn', 'assetId': art[0], 'spaceId': 'world-main', 'x': spawn_at[0], 'z': spawn_at[1], 'width': 1, 'height': 1, 'rotation': 0, 'kind': 'spawn'}),
     op(type='gameplay.set', gameplay={'playerCharacterId': 'hero', 'startingGold': 0}))
revision = doc()['revision']
wait(lambda: window.title(EDITOR).endswith(f' r{revision}'), 120, .2)
time.sleep(2)
call('POST', '/api/host/redraw?frames=400'); time.sleep(8)
report['editorFrameMs'] = frame()
window.click(view, width // 2, height // 2); time.sleep(.3)
window.key(view, 0x74)  # F5: Play, as the author starts it.
report['playStarted'] = bool(wait(lambda: call('GET', '/api/host/play-session').get('sessionId'), 180, .5))
time.sleep(15)  # Pictures and the chibi pack load; the first frames are not the ones a player keeps seeing.
started = frame()['frames']
time.sleep(20)
report['gameFrameMs'] = frame()
report['gameFramesInWindow'] = report['gameFrameMs']['frames'] - started
window.capture(EDITOR, WORK / 'variations-play.bmp')
window.key(view, 0x1B); time.sleep(2)
(WORK / 'variations-live.json').write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf-8')
print(json.dumps(report, ensure_ascii=False))
