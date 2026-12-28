from pathlib import Path
import json,copy,shutil,subprocess
engine=Path(__file__).resolve().parents[2];review=engine/'art-reviews/horse-prototype';file=review/'asset-composer-project.json';p=json.loads(file.read_text('utf-8'));horse=next(t for t in p['templates'] if t['id']=='horse_common_bay');ref=next(t for t in p['templates'] if any(b['id']=='review_ground' for b in t['bones']))
if not any(b['id']=='review_ground' for b in horse['bones']):
 horse['bones'].append(copy.deepcopy(next(b for b in ref['bones'] if b['id']=='review_ground')));horse['boneParts'].append(copy.deepcopy(next(b for b in ref['boneParts'] if b['id']=='review_ground')))
file.write_text(json.dumps(p,ensure_ascii=False,separators=(',',':')),'utf-8')
subprocess.run(['ffmpeg','-v','error','-y','-framerate','24','-i',str(review/'motion/%03d.png'),'-c:v','libwebp_anim','-quality','82','-loop','0',str(review/'preview.webp')],check=True)
for folder in [engine/'assets/horse-rig-v1',Path('D:/asset-composer/artifacts/asset-composer/public/asset-packs/horse-rig-v1')]:
 m=json.loads((folder/'parts.json').read_text('utf-8'));m.update(status='prototype-needs-author-decision',reviewIssues=['visible neck and leg joins','puppet-like gallop'],reviewed=False);(folder/'parts.json').write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n','utf-8')
for name in ['chibiHorsePrototype.ts','horsePrototype.test.ts']:
 src=Path('D:/asset-composer/artifacts/asset-composer')/('tests' if name.endswith('.test.ts') else 'src/data')/name;shutil.copy2(src,engine/'tools/horse-authoring'/name)
print('Review preserved; horse remains unchecked')
