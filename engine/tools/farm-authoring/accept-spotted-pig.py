"""Record the eight reviewed recolours; preserve the other HTML rows and animals."""
from pathlib import Path
import hashlib,json,os,re,sys

assert '--reviewed' in sys.argv, 'Inspect all native sheets and Composer playback before acceptance.'
engine=Path(__file__).resolve().parents[2]
out=engine/'art-reviews/spotted-pig-palette'
pack=engine/'assets/chibi-farm-v1'
public=Path(os.environ.get('THEEND_ASSET_COMPOSER_ROOT','D:/asset-composer/artifacts/asset-composer'))/'public/asset-packs/chibi-farm-v1'
manifest=json.loads((pack/'manifest.json').read_text('utf-8'))
baseline=json.loads((out/'baseline-manifest.json').read_text('utf-8'))
current={a['id']:a for a in manifest['animations']}
for a in baseline['animations']:assert current[a['id']]==a,a['id']
for source,sha in json.loads((out/'source-hashes.json').read_text('utf-8')).items():
    assert hashlib.sha256(Path(source).read_bytes()).hexdigest()==sha,source
motions=[a for a in manifest['animations']if a['beast']=='pig_spotted']
assert len(motions)==8
page=engine/'docs/materials/index.html';html=page.read_text('utf-8');accepted=[];sheets={}
for a in motions:
    base=current[a['variantOf']]
    for field in ['frames','frameWidth','frameHeight','pivot','pixelsPerMetre','fps','durationMs','loop','holdLast']:
        assert a[field]==base[field],(a['id'],field)
    for d,f in a['directions'].items():
        assert hashlib.sha256((pack/f).read_bytes()).hexdigest()==a['sha256'][d]
        review=out/'native'/f'pig_spotted-{a["action"]}-{d}-review.png'
        sheets[review.name]=hashlib.sha256(review.read_bytes()).hexdigest()
    diagnostic=json.loads((out/'native'/f'pig_spotted-{a["action"]}-review.json').read_text('utf-8'))
    assert diagnostic['profiles']==['right','left'] and diagnostic['xray']['supported'] is False
    pattern=r'^\[ \] \| '+re.escape(a['id'])+r' \|[^\n]*'
    html,n=re.subn(pattern,lambda match:match[0].replace('[ ]','[x]',1)+' | engine/assets/chibi-farm-v1/'+a['directions']['right'],html,flags=re.M)
    assert n==1,a['id']
    accepted.append(a['id'])
for species in manifest['species']:
    if species['id']=='pig_spotted':species['openActions']=[]
manifest['reviewedPaletteVariants']=list(dict.fromkeys(manifest.get('reviewedPaletteVariants',[])+['pig_spotted']))
for folder in [pack,public]:
    (folder/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf-8')
page.write_text(html,'utf-8')
(out/'accepted.json').write_text(json.dumps(dict(species='pig_spotted',actions=accepted,artistReviewed=True,authorApprovalPending=True,sourceFramesUnchanged=64,otherAnimationRecordsUnchanged=len(baseline['animations']),nativeReviewSheets=sheets,method='native editable SVG colour transfer of accepted pig_pink cels',anatomicalXray='unsupported for monolithic painted cels'),ensure_ascii=False,indent=2)+'\n','utf-8')
print('Marked eight inspected pig_spotted rows; all original animation records and source frames preserved')
