"""Record the reviewed four missing actions; retain all previously accepted wolf records."""
from pathlib import Path
import json,subprocess,re,shutil,hashlib

here=Path(__file__).parent
repo=here.parents[2]
out=repo/'engine/assets/chibi-wolves-v1'
review=repo/'engine/art-reviews/wolves'
composer=Path('D:/asset-composer/artifacts/asset-composer')
manifest=json.loads((out/'manifest.json').read_text('utf-8'))
accepted=json.loads(subprocess.check_output(['git','show','HEAD:engine/assets/chibi-wolves-v1/manifest.json'],cwd=repo))
records={a['id']:a for a in manifest['animations']}
for a in accepted['animations']:
    assert records[a['id']]==a,('accepted record changed',a['id'])
    for direction,file in a['directions'].items():
        assert hashlib.sha256((out/file).read_bytes()).hexdigest()==a['sha256'][direction]
old_ids={a['id'] for a in accepted['animations']}
manifest['animations']=[records[a['id']] for a in accepted['animations']]+[a for a in manifest['animations'] if a['id'] not in old_ids]
manifest['actions']=list(dict.fromkeys(accepted['actions']+['idle','walk','hurt','eat']))
assert len(manifest['animations'])==30
manifest['status']='native-composer-reviewed'
manifest['artReview']={
    'project':'engine/art-reviews/wolves/asset-composer-project.json',
    'preview':'engine/art-reviews/wolves/preview.webp',
    'normalSheets':'engine/art-reviews/wolves/wolf_<color>_<action>-<right|left>-review.png',
    'diagnostics':'engine/art-reviews/wolves/validation.json',
    'xray':{'supported':False,'reason':'Full-painted-cel sprites have one root, without segmented anatomical limb parts; shared buildAnimationReview reports XRAY_UNSUPPORTED.'},
    'nativeUi':'All 10 actions selectable. Grey walk/hurt/eat and black walk, white idle played on meadow in Asset Composer.'
}
for directory in [out,composer/'public/asset-packs/chibi-wolves-v1']:
    (directory/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf-8')
page=repo/'engine/docs/materials/index.html'
text=page.read_text('utf-8')
for color in ['grey','black','white']:
    for action in ['idle','walk','hurt','eat']:
        key='wolf_'+color+'_'+action
        pattern=r'^\[ \] \| '+key+r' \|[^\n]*'
        match=re.search(pattern,text,re.M)
        assert match,('missing unchecked row',key)
        line=match[0].rstrip('\r')
        replacement=line.replace('[ ]','[x]',1)+' | engine/assets/chibi-wolves-v1/'+key+'-right.png'
        text=text[:match.start()]+replacement+text[match.end():]
page.write_text(text,'utf-8')
validation=json.loads((review/'validation.json').read_text('utf-8'))
validation.update(manifestSha256=hashlib.sha256((out/'manifest.json').read_bytes()).hexdigest(),nativeUi=manifest['artReview']['nativeUi'],previousAcceptedRecordsUnchanged=len(accepted['animations']))
(review/'validation.json').write_text(json.dumps(validation,ensure_ascii=False,indent=2)+'\n','utf-8')
shutil.copy2(composer/'src/data/chibiWolves.ts',here/'chibiWolves.ts')
shutil.copy2(composer/'tests/chibiWolves.test.ts',here/'chibiWolves.test.ts')
print('Reviewed 12 missing actions, 24 new strips. All 18 accepted records and 36 accepted PNG hashes unchanged. Checklist updated.')
