"""Reuse the approved hand pack. Keep the newly painted alternative as a draft."""
from pathlib import Path
import json,shutil,hashlib
engine=Path(__file__).resolve().parents[2]
public=Path('D:/asset-composer/artifacts/asset-composer/public/asset-packs')
draft=engine/'art-reviews/chibi-seated/unused-palms';draft.mkdir(parents=True,exist_ok=True)
for folder in [public/'chibi-hands-v1',engine/'assets/chibi-hands-v1']:
 manifest=json.loads((folder/'manifest.json').read_text('utf-8'))
 for a in manifest['assets']:
  if a['pose']!='lap':continue
  f=folder/a['file']
  if f.exists():
   assert f.parent.resolve()==folder.resolve()
   assert hashlib.sha256(f.read_bytes()).hexdigest()==a['sha256'],('edited draft preserved',f)
   shutil.copy2(f,draft/f.name);f.unlink()
 manifest['assets']=[a for a in manifest['assets'] if a['pose']!='lap'];manifest['poses']=[p for p in manifest['poses'] if p['id']!='lap']
 (folder/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf-8')
for palette in ['warm','light','dark','olive','leather','steel']:
 src=public/'chibi-hands-v1'/('relaxed_'+palette+'_right.png')
 shutil.copy2(src,public/'chibi-tokens-v1'/('seated_palm_'+palette+'.png'))
print('Seated palms now reuse existing relaxed hand pixels; alternatives archived')
