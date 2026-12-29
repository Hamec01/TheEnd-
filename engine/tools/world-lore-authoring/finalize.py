"""Verify the delivered world batch and its actual Composer UI exports."""
from pathlib import Path
from PIL import Image
from collections import Counter
import hashlib,json

engine=Path(__file__).resolve().parents[2]
here=Path(__file__).parent
review=engine/'art-reviews/world-lore-v1'
rows=json.loads((review/'packing.json').read_text('utf-8'))
queue=json.loads((here/'queue.json').read_text('utf-8'))
assert len(rows)==len(queue)==121 and all(r['reviewed']for r in rows)
assert {r['id']for r in rows}=={r['id']for r in queue}
trunks=json.loads((review/'trunks.json').read_text('utf-8'))
assert set(trunks)=={'pic_'+r['id']for r in rows if r['id'].startswith('tree_')}
for t in trunks.values():assert 0<t['x']<1 and 0<t['ground']<=1 and 0<t['radius']<.5

native={}
for family,expected in [('veins',3),('tree',12),('node',9),('flora',21),('fire',1)]:
    folder=review/'native'/(family+'-ui')
    # Older vein review ZIP was extracted directly into this folder.
    files=list(folder.rglob('*.atlas.json'))
    assert len(files)==expected,(family,len(files))
    frameCounts=[]
    for file in files:
        atlas=json.loads(file.read_text('utf-8'))
        image=Image.open(file.with_name(file.name.replace('.atlas.json','.png')))
        assert image.mode=='RGBA'
        frames=list(atlas['frames'].values())
        assert len(frames)==(8 if family=='fire'else 1)
        for f in frames:
            b=f['frame'];cell=image.crop((b['x'],b['y'],b['x']+b['w'],b['y']+b['h']))
            assert cell.getchannel('A').getbbox(),(family,file.name,'empty frame')
        frameCounts.append(len(frames))
    native[family]=dict(sheets=len(files),frames=sum(frameCounts))

pack=engine/'assets/materials-v1'
animation=json.loads((pack/'tree_feralas_dance.animation.json').read_text('utf-8'))
assert animation['frames']==8 and animation['fps']==16 and animation['loop']
for file,digest in animation['sha256'].items():assert hashlib.sha256((pack/file).read_bytes()).hexdigest()==digest
fire=Image.open(pack/animation['overlayFile']);wood=Image.open(pack/animation['baseFile'])
assert fire.mode==wood.mode=='RGBA'and fire.size==(3600,450)and wood.size==(450,450)
hashes=[]
for i in range(8):
    frame=fire.crop((450*i,0,450*(i+1),450));b=frame.getchannel('A').getbbox()
    assert b and min(b[0],b[1],450-b[2],450-b[3])>=4
    hashes.append(hashlib.sha256(frame.tobytes()).hexdigest())
assert len(set(hashes))==8
project=json.loads((review/'native/fire-project.json').read_text('utf-8'))
assert project['templates'][0]['boneParts'][1]['attachmentFrameMode']=='preserve'
assert len(project['animationClips'][0]['attachments'][0]['keyframes'])==8

report=dict(accepted=121,byFamily=dict(Counter(r['id'].split('_')[0]for r in rows)),
    nativeUIExports=native,treeTrunks=len(trunks),separateFlameFrames=len(set(hashes)),
    gameSpriteBytes=sum((pack/(r['id']+'.png')).stat().st_size for r in rows),
    checks=['all selected rows accepted','all native UI atlas frames nonempty','tree anchors normalized',
            'separate wood and eight distinct flame frames','animation source hashes','preserved attachment camera'])
(review/'delivery-validation.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n','utf-8')
jobs=json.loads((here/'jobs.json').read_text('utf-8'))
for job in jobs:job['status']='accepted'
(here/'jobs.json').write_text(json.dumps(jobs,ensure_ascii=False,indent=2)+'\n','utf-8')
print(json.dumps(report,ensure_ascii=False))
