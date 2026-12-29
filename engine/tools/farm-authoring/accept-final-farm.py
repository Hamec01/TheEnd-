"""Accept only the four explicitly reviewed farm identities and preserve prior art."""
from pathlib import Path
import json,hashlib,os,re,sys
assert '--reviewed' in sys.argv,'Inspect every native sheet and the Composer previews first.'
engine=Path(__file__).resolve().parents[2];out=engine/'art-reviews/farm-final-20261229';pack=engine/'assets/chibi-farm-v1'
public=Path(os.environ.get('THEEND_ASSET_COMPOSER_ROOT','D:/asset-composer/artifacts/asset-composer'))/'public/asset-packs/chibi-farm-v1'
m=json.loads((pack/'manifest.json').read_text('utf-8'));baseline=json.loads((out/'baseline-manifest.json').read_text('utf-8'));current={a['id']:a for a in m['animations']}
for a in baseline['animations']:assert current[a['id']]==a,a['id']
for source,sha in json.loads((engine/'art-reviews/brown-cow-palette/source-hashes.json').read_text('utf-8')).items():assert hashlib.sha256(Path(source).read_bytes()).hexdigest()==sha,source
keys={'cow_brown':8,'goose_white':10,'bull_black':10,'ram_white':10};sheets={};accepted=[]
page=engine/'docs/materials/index.html';html=page.read_text('utf-8')
for key,count in keys.items():
 motions=[a for a in m['animations']if a['beast']==key];assert len(motions)==count,(key,len(motions))
 for a in motions:
  for d,f in a['directions'].items():
   assert hashlib.sha256((pack/f).read_bytes()).hexdigest()==a['sha256'][d]
   assert (pack/f).read_bytes()==(public/f).read_bytes()
   review=out/'native'/f'{key}-{a["action"]}-{d}-review.png';sheets[review.name]=hashlib.sha256(review.read_bytes()).hexdigest()
  diagnostic=json.loads((out/'native'/f'{key}-{a["action"]}-review.json').read_text('utf-8'));assert diagnostic['profiles']==['right','left'] and diagnostic['xray']['supported'] is False
  html,n=re.subn(r'^\[ \] \| '+re.escape(a['id'])+r' \|[^\n]*',lambda match:match[0].replace('[ ]','[x]',1)+' | engine/assets/chibi-farm-v1/'+a['directions']['right'],html,flags=re.M);assert n==1,a['id'];accepted.append(a['id'])
for spec in m['species']:
 if spec['id']in keys:spec['openActions']=[]
m['reviewedPaletteVariants']=list(dict.fromkeys(m.get('reviewedPaletteVariants',[])+['cow_brown']))
m['reviewedSpecies']=list(dict.fromkeys(m.get('reviewedSpecies',[])+list(keys)))
for folder in [pack,public]:(folder/'manifest.json').write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n','utf-8')
page.write_text(html,'utf-8')
(out/'accepted.json').write_text(json.dumps(dict(species=keys,actions=accepted,artistReviewed=True,authorApprovalPending=True,oldAnimationRecordsUnchanged=len(baseline['animations']),cowSourceFramesUnchanged=64,nativeReviewSheets=sheets,anatomicalXray='XRAY_UNSUPPORTED for monolithic painted cels'),ensure_ascii=False,indent=2)+'\n','utf-8')
print('Marked 38 inspected farm rows; all',len(baseline['animations']),'prior animations preserved')
