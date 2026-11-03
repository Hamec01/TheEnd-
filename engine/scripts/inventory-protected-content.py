"""Read-only protected graph/source passports from local content + raw browser exports."""
import hashlib
import json
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'engine/migration/audit/protected-registry.json'
def load(path): return json.loads(path.read_text(encoding='utf-8-sig'))
def hash_value(v): return hashlib.sha256(json.dumps(v,sort_keys=True,ensure_ascii=False).encode()).hexdigest()
def main():
    content = load(ROOT / 'apps/backend/data/theend_content.local.json')
    content = content.get('content', content)
    sources = [('local-content', content['professionSkills'], [])]
    exports = []
    for p in sorted((ROOT / 'engine/migration/audit').glob('browser-*.json')):
        d = load(p); data = {k:v for group in d['datasets'].values() for k,v in group.items()}
        skills = json.loads(data['theend.professionSkills.v2']) if 'theend.professionSkills.v2' in data else []
        branches = json.loads(data['theend.professionBranches.v1']) if 'theend.professionBranches.v1' in data else []
        sources.append((d['origin'], skills, branches))
        exports.append({'file':str(p.relative_to(ROOT)), 'origin':d['origin'], 'sha256':hashlib.sha256(p.read_bytes()).hexdigest(),
                        'counts':{group:len(values) for group,values in d['datasets'].items()},
                        'branchKeyPresent':'theend.professionBranches.v1' in data})
    passports = []
    for source, skills, branches in sources:
        ids = {s['id'] for s in skills}
        for profession in sorted({s['professionId'] for s in skills} | {b['professionId'] for b in branches}):
            nodes = [s for s in skills if s['professionId'] == profession]
            bs = [b for b in branches if b['professionId'] == profession]
            edges = [{'from':required,'to':s['id'],'kind':'requiredSkillIds'} for s in nodes for required in s.get('requiredSkillIds',[])]
            adjacency = {s['id']:s.get('requiredSkillIds',[]) for s in nodes}
            cycles=[]
            def visit(node, stack):
                if node in stack: cycles.append(stack[stack.index(node):]+[node]); return
                for child in adjacency.get(node,[]): visit(child,stack+[node])
            for node in adjacency: visit(node,[])
            passports.append({'source':source,'treeId':profession,'nodeCount':len(nodes),'branchCount':len(bs),'edgeCount':len(edges),
                'rootNodes':[s['id'] for s in nodes if not s.get('requiredSkillIds')], 'nodeIds':[s['id'] for s in nodes],
                'edges':edges,'danglingEdges':[e for e in edges if e['from'] not in ids],'cycles':cycles,
                'branches':bs,'nodes':nodes,'effectTypes':sorted({e['type'] for s in nodes for e in s.get('effects',[])}),
                'implicitRules':['professionSkillTreeUtils.isBlacksmithStarterComplete','professionSkillTreeUtils.canUnlockFinalBlacksmithTrial: >=2 selected master paths with >=5 learned skills each'] if profession=='blacksmith' else [],
                'runtimeParity':'not-verified','progressSources':[e['file'] for e in exports]})
    variants = [
        ('MINI-01','blacksmith','apps/frontend/src/features/blacksmith','packages/rpg-domain/src/blacksmith-session.ts'),
        ('MINI-02','mining','apps/frontend/src/features/mining','apps/frontend/src/services/miningRuntime.ts'),
        ('MINI-03a','carpenter-workshop','apps/frontend/src/professions/carpenter/game/CarpenterWorkshopGame.tsx','apps/frontend/src/professions/carpenter/game/CarpenterWorkshopGameCommit.ts'),
        ('MINI-03b','carpenter-craft','apps/frontend/src/professions/carpenter/game/craftMiniGame','apps/frontend/src/professions/carpenter/game/carpenterCraftMiniGameAdapter.ts'),
        ('MINI-03c','carpenter-arcade','apps/frontend/src/professions/carpenter/minigames/arcade',None),
        ('MINI-04a','woodcutter','mini-games/Woodcutter-Mini/artifacts/3d-game/src/game/scenes/GameScene.ts',None),
        ('MINI-04b','sawing','mini-games/Woodcutter-Mini/artifacts/3d-game/src/game/scenes/SawScene.ts',None),
        ('MINI-05','fishing','mini-games/Profession-Game-Maker/lib/fishing-mini-game/src/FishingMiniGame.ts',None),
        ('MINI-06','jeweler','mini-games/Profession-Game-Maker/lib/jeweler-mini-game/src/JewelerMiniGame.ts',None),
        ('MINI-07','rune-carver','mini-games/Profession-Game-Maker/lib/rune-carver/src/RuneCarverMiniGame.ts',None)]
    mini=[{'id':i,'variant':v,'sources':[p for p in [a,b] if p], 'sourcesExist':all((ROOT/p).exists() for p in [a,b] if p),'parity':'not-verified'} for i,v,a,b in variants]
    diffs=[]
    base={s['id']:s for s in content['professionSkills']}
    for source,skills,_ in sources[1:]:
        other={s['id']:s for s in skills}
        diffs.append({'source':source,'missingIds':sorted(base.keys()-other.keys()),'extraIds':sorted(other.keys()-base.keys()),
                      'differentIds':[i for i in sorted(base.keys()&other.keys()) if hash_value(base[i])!=hash_value(other[i])],
                      'fieldDifferences':{i:[k for k in sorted(base[i].keys()|other[i].keys()) if base[i].get(k)!=other[i].get(k)] for i in sorted(base.keys()&other.keys()) if hash_value(base[i])!=hash_value(other[i])}})
    report={'ticket':'MIG-002','browserExports':exports,'professionTrees':passports,'professionSkillConflicts':diffs,
            'combatSkillDefinitions':content['skills'],'combatGraphSources':['apps/frontend/src/admin/skills','packages/rpg-domain/src/skills'],
            'miniGames':mini,'missingGameplaySources':['mini-games/Gemstone-Miner'],
            'scope':'All source files archived; graph passports cover explicit profession prerequisites. Combat/rune/shamanism and implicit code rules require further semantic trace audit. No runtime parity claimed.'}
    OUT.write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
    print(json.dumps({'report':str(OUT),'passports':len(passports),'variants':len(mini),'conflicts':[{'source':d['source'],'differentIds':len(d['differentIds'])} for d in diffs]},ensure_ascii=False))
if __name__=='__main__':main()
