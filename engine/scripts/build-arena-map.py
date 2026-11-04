"""Builds the "Песчаная арена" world through the running editor's public API (same commands as the UI).
Usage: python build-arena-map.py [--bot]   (editor must run: OPEN WORLD EDITOR.cmd)
Creates a NEW project; existing projects are not touched. --bot plays the quest and the arena via the API."""
import json, math, sys, time, uuid, urllib.request
from pathlib import Path

BASE = 'http://127.0.0.1:5388'
STARTER = Path(__file__).resolve().parents[2] / 'apps/frontend/src/engine/arenaStarter.json'

def call(method, path, body=None):
    data = None if body is None else json.dumps(body).encode()
    req = urllib.request.Request(BASE + path, data=data, method=method, headers={'Content-Type': 'application/json'})
    try:
        with urllib.request.urlopen(req, timeout=60) as r: return json.loads(r.read())
    except urllib.error.HTTPError as e: raise SystemExit(f'{method} {path}: {e.code} {e.read().decode()}')

def op(t, **kw): return {'type': t, 'name': None, 'width': None, 'depth': None, 'assetId': None, **kw}

class World:
    def __init__(self, name, w, d):
        self.p = call('POST', '/api/foundation/projects', {'name': name, 'width': w, 'depth': d})['project']
        self.library = {e['id']: e for e in call('GET', '/api/library')['entries']}
        self.prefabs = set()
    def edit(self, *ops):
        r = call('POST', '/api/foundation/commands', {'protocolVersion': 1, 'commandId': 'cmd-' + uuid.uuid4().hex, 'projectId': self.p['id'],
                                                      'expectedRevision': self.p['revision'], 'type': 'editor.batch', 'operations': list(ops)})
        if not r['result']['accepted']: raise SystemExit('rejected: ' + '; '.join(d['message'] for d in r['result']['diagnostics']))
        self.p = r['snapshot']['project']
    def paint(self, material, radius, points):
        self.edit(op('terrain.paint', terrainStroke={'id': 'terrain-' + uuid.uuid4().hex, 'spaceId': 'world-main', 'material': material, 'radius': radius,
                                                     'points': [{'x': x, 'z': z} for x, z in points]}))
    def sprite(self, entry_id, x, z, scale=1.0, name=None):
        entry = self.library.get(entry_id)
        if not entry: print('  нет в библиотеке:', entry_id); return
        result = call('POST', f"/api/foundation/projects/{self.p['id']}/library-asset?entryId={entry_id}", {}); asset = result['asset']
        prefab_id = ('prefab-lib-' + entry_id)[:100]; ops = []
        if prefab_id not in self.prefabs:
            components = {'graphics': {'assetId': asset['id'], 'defaultClip': '', 'autoplay': False}}
            if result.get('physics'): components['physics'] = result['physics']  # world law footprint
            ops.append(op('prefab.upsert', prefab={'id': prefab_id, 'name': entry['name'], 'kind': 'object', 'components': components})); self.prefabs.add(prefab_id)
        w = entry['worldWidth'] * scale
        ops.append(op('object.place', placement={'id': 'object-' + uuid.uuid4().hex, 'assetId': asset['id'], 'prefabId': prefab_id, 'spaceId': 'world-main',
            'x': x, 'z': z, 'width': w, 'height': w * entry['aspect'], 'rotation': 0, 'kind': 'object', 'name': name or entry['name'], 'layer': 0, 'visible': True, 'locked': False}))
        self.edit(*ops)
    def marker(self, kind, x, z, size, name, definition=None, placement_kind='object', layer=0):
        asset = call('POST', f"/api/foundation/projects/{self.p['id']}/marker-asset?kind={kind}", {})
        placement = {'id': 'object-' + uuid.uuid4().hex, 'assetId': asset['id'], 'spaceId': 'world-main', 'x': x, 'z': z, 'width': size, 'height': size,
                     'rotation': 0, 'kind': placement_kind, 'name': name, 'layer': layer, 'visible': True, 'locked': False}
        if definition:
            placement['overrides'] = {'links': {'definitionId': definition}}
            if placement_kind == 'npc': placement['overrides']['interaction'] = {'enabled': True, 'action': 'talk', 'prompt': 'Поговорить', 'radius': 2}
        self.edit(op('object.place', placement=placement)); return placement['id']

def build():
    starter = json.loads(STARTER.read_text(encoding='utf-8'))
    w = World('Песчаная арена', 90, 80)
    print('Проект', w.p['id'])
    w.edit(*[op('skill.upsert', skill=s) for s in starter['skills']], *[op('item.upsert', item=i) for i in starter['items']],
           *[op('character.upsert', character=c) for c in starter['characters']], *[op('arena.upsert', arena=a) for a in starter['arenas']],
           *[op('quest.upsert', quest=q) for q in starter['quests']], op('gameplay.set', gameplay=starter['gameplay']))
    ax, az = 58, 40
    # Ground: sand ring of the arena, a dirt road from the village, a pond that blocks movement.
    w.paint('sand', 11.5, [(ax, az)])
    w.paint('dirt', 1.8, [(10, 40), (25, 41), (40, 40), (46.5, 40)])
    w.paint('dirt', 1.4, [(25, 41), (24, 55), (20, 64)])
    w.paint('water', 4.5, [(22, 16), (26, 18), (30, 17)])
    w.paint('sand', 2.2, [(19, 20), (33, 20)])
    # Arena: the ring marker (gameplay) and lanterns/benches around it from the Composer village pack.
    w.marker('arena', ax, az, 20, 'Песчаная арена', 'arena_sand', layer=-1)
    for i in range(10):
        a = i / 10 * math.tau + .3
        if abs(math.cos(a) + 1) < .25: continue  # keep the west entrance open
        w.sprite('village_v1_lantern_post', ax + math.cos(a) * 12.8, az + math.sin(a) * 12.8, .8)
    w.sprite('village_v1_carved_bench', ax, az - 14.5); w.sprite('village_v1_carved_bench', ax, az + 15)
    w.sprite('village_v1_notice_board', 43, 35.5, name='Доска арены')
    # Village near the spawn.
    for entry, x, z in [('village_v1_small_inn', 12, 28), ('village_v1_timber_home', 20, 52), ('village_v1_well_pavilion', 16, 45),
                        ('village_v1_market_cart', 30, 34), ('village_v1_rain_barrel', 9, 33), ('village_v1_flower_planter', 18, 36)]:
        w.sprite(entry, x, z)
    # Nature: forest edge, rocks and mountains on the north border.
    for i, entry in enumerate(['nature_v1_elm', 'nature_v1_maple', 'nature_v1_spruce', 'nature_v1_aspen', 'nature_v1_fir', 'nature_v1_poplar'] * 3):
        a = i * 2.39996; r = 5 + (i * 7) % 9
        x, z = 74 + math.cos(a) * r * .9, 68 + math.sin(a) * r * .6
        if 0 < x < 90 and 0 < z < 80: w.sprite(entry, x, z)
    for i, entry in enumerate(['nature_v1_elm', 'nature_v1_spruce', 'nature_v1_fir', 'nature_v1_aspen'] * 2):
        w.sprite(entry, 40 + i * 4.5, 68 + (i % 3) * 3)
    for x, z, entry in [(44, 22, 'nature_v1_granite'), (71, 24, 'nature_v1_moss_boulders'), (74, 52, 'nature_v1_granite'), (36, 58, 'nature_v1_sandstone'), (30, 26, 'nature_v1_pebbles')]:
        w.sprite(entry, x, z)
    for i, entry in enumerate(['nature_v1_green_range', 'nature_v1_granite_range', 'nature_v1_green_range', 'nature_v1_forest_range']):
        w.sprite(entry, 14 + i * 20, 5, 3.2)
    # Gameplay markers: spawn, quest giver, open-world enemies outside the arena.
    w.marker('spawn', 8, 40, 2, 'Точка появления', placement_kind='spawn')
    w.marker('npc', 44, 38.5, 2, 'Мастер арены', 'char_arena_master', 'npc')
    w.marker('enemy', 30, 64, 2, 'Разбойник у дороги', 'char_bandit', 'npc')
    w.marker('enemy', 34, 67, 2, 'Разбойник у дороги', 'char_bandit', 'npc')
    w.marker('enemy', 30, 24, 2, 'Шаман у пруда', 'char_shaman', 'npc')
    diag = call('GET', f"/api/foundation/projects/{w.p['id']}/gameplay-diagnostics")
    print('Ошибки контента:', [d['message'] for d in diag['errors']] or 'нет', '| объектов:', len(w.p['placements']), '| мазков:', len(w.p['terrainStrokes']))
    return w

def bot(w):
    pkg = call('POST', f"/api/foundation/projects/{w.p['id']}/publish?revision={w.p['revision']}", {})
    sid = call('POST', f"/api/foundation/packages/{pkg['id']}/play", {})['session']['id']
    snap = lambda: call('GET', f'/api/foundation/sessions/{sid}')['world']
    send = lambda **i: call('POST', f'/api/foundation/sessions/{sid}/input', i)
    master = next(p['id'] for p in w.p['placements'] if p.get('name') == 'Мастер арены')
    arena = next(p['id'] for p in w.p['placements'] if p.get('name') == 'Песчаная арена')
    def walk_to(target, seconds=25):
        send(type='interact', targetId=target); end = time.time() + seconds
        while time.time() < end and snap()['actors'][0]['order'] == 'interact': time.sleep(.2)
    walk_to(master); print('Задание:', [q['questId'] + ':' + q['status'] for q in snap()['quests']])
    walk_to(arena); started = time.time(); casts = 0
    skills = ['skill_cleave', 'skill_fire_bolt', 'skill_dash', 'skill_earth_rift']
    while time.time() - started < 150:
        world = snap()
        if world.get('arena') is None: break
        hero = world['actors'][0]
        if hero['hp'] < 55 and 'item_health_potion' in world['bag']: send(type='use', itemId='item_health_potion')
        enemies = [a for a in world['actors'] if a.get('arenaRunId') and a['team'] == 'hostile' and a['action'] != 'dead']
        if enemies and hero['action'] == 'idle':
            e = min(enemies, key=lambda a: math.dist((a['x'], a['z']), (hero['x'], hero['z'])))
            ready = [s for s in skills if not any(c['skillId'] == s for c in hero.get('cooldowns', []))]
            dist = math.dist((e['x'], e['z']), (hero['x'], hero['z']))
            if ready and dist < 8 and ready[0] != 'skill_dash': send(type='cast', skillId=ready[0], x=e['x'], z=e['z']); casts += 1
            elif hero['order'] != 'attack': send(type='attack', targetId=e['id'])
        time.sleep(.15)
    world = snap()
    print(f'Арена: {"победа" if any("Победа на арене" in e["text"] for e in world["log"]) else "не завершена"} за {time.time() - started:.0f} с, умений применено {casts}, HP {world["actors"][0]["hp"]:.0f}')
    walk_to(master)
    world = snap()
    print('Квест:', [q['status'] for q in world['quests']], '| золото', world['gold'], '| опыт', world['xp'], '| сумка', world['bag'], '| надето', world.get('equippedWeaponId'))
    call('POST', f'/api/foundation/sessions/{sid}/stop', {})
    return world

if __name__ == '__main__':
    world = build()
    if '--bot' in sys.argv: bot(world)
