"""Read actual admin records/assets, compile a village snapshot, and verify C# round-trip."""
import json
import struct
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
BRIDGE = 'http://127.0.0.1:5387/api/editor/village/'
sessions = []

def request(url, body=None):
    req = urllib.request.Request(url, data=None if body is None else json.dumps(body).encode(), headers={'Content-Type': 'application/json'})
    with urllib.request.urlopen(req, timeout=15) as response:
        raw = response.read()
        return json.loads(raw) if raw else None

try:
    catalogue = request('http://127.0.0.1:3000/api/content/npcs')
    if isinstance(catalogue, dict):
        catalogue = catalogue.get('items', catalogue.get('data'))
    by_id = {n['id']: n for n in catalogue}
    original = json.loads((ROOT / 'output/npc-catalog-before-village-visuals.json').read_text(encoding='utf-8-sig'))
    assert all(by_id[n['id']] == n for n in original), 'Existing NPC records changed'
    project = request(BRIDGE + 'template')
    project['npcDefinitions'] = []
    for kind in ('blacksmith', 'elder', 'guard', 'enemy'):
        npc = by_id[f'npc_village_{kind}_v1']
        definition = {key: npc[key] for key in ('id', 'name', 'description', 'updatedAt')}
        for side in ('Right', 'Left'):
            path = npc[f'worldSprite{side}Url']
            definition[f'sprite{side}Url'] = path
            with urllib.request.urlopen('http://127.0.0.1:5173' + path) as response:
                png = response.read()
            assert png[:8] == b'\x89PNG\r\n\x1a\n' and struct.unpack('>II', png[16:24]) == (256, 256)
        project['npcDefinitions'].append(definition)
        for obj in project['objects']:
            if obj['kind'] == kind:
                obj.update(npcId=npc['id'], name=npc['name'])
    assert sum(bool(o.get('npcId')) for o in project['objects']) == 5
    game = request(BRIDGE + 'play', project)
    sessions.append(game['id'])
    assert game['project']['npcDefinitions'] == project['npcDefinitions']
    save = request(BRIDGE + game['id'] + '/save', {})
    restored = request(BRIDGE + 'load', save)
    sessions.append(restored['id'])
    assert restored['project'] == game['project']
    (ROOT / 'output/admin-village-linked.village.json').write_text(json.dumps(game['project'], ensure_ascii=False, indent=2), encoding='utf-8')
    print('PASS: original 34 NPCs unchanged; 4 admin records / 8 PNGs / 5 placements; C# play/save/load preserve snapshot.')
finally:
    for session in sessions:
        request(BRIDGE + session + '/close', {})
