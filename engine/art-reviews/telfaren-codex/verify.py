"""Independent checks of the files handed to the programmer."""
from pathlib import Path
import json,hashlib
from PIL import Image
import numpy as np

base=Path(__file__).resolve().parent
repo=base.parents[2]
manifest=json.loads((base/'delivery/manifest.json').read_text('utf-8'))
report={'assets':len(manifest['assets']),'tiles':[],'effects':[],'sources':[]}
families={}
for asset in manifest['assets']:
    p=base/'delivery'/asset['file']
    assert hashlib.sha256(p.read_bytes()).hexdigest()==asset['sha256'],p
    im=Image.open(p)
    assert im.mode=='RGBA',p
    assert im.size==(asset['imageWidth'],asset['imageHeight']),p
    a=np.array(im)
    if asset.get('tile'):
        assert im.size==(1024,1024),p
        assert a[:,:,3].min()==255,p
        assert np.array_equal(a[:,0],a[:,-1]) and np.array_equal(a[0],a[-1]),p
        report['tiles'].append(asset['key'])
        if asset.get('sourceBase'):
            original=repo/asset['sourceBase']
            assert hashlib.sha256(original.read_bytes()).hexdigest()==asset['sourceBaseSha256'],original
            old=np.array(Image.open(original).convert('RGBA'))
            assert np.array_equal(a[:,0],old[:,0]) and np.array_equal(a[:,-1],old[:,-1]),asset['key']
            assert np.array_equal(a[0],old[0]) and np.array_equal(a[-1],old[-1]),asset['key']
            drift=float(np.abs(a[:,:,:3].mean((0,1))-old[:,:,:3].mean((0,1))).max())
            assert drift<6,(asset['key'],drift)
            report['sources'].append({'key':asset['key'],'meanRgbDriftMax':round(drift,3),'originalUnchanged':True})
            families.setdefault(asset['family'],[]).append(a)
    elif asset['kind']=='effect-strip':
        w,h,n=asset['frameWidth'],asset['frameHeight'],asset['frames']
        assert im.size==(w*n,h)
        frames=[a[:,i*w:(i+1)*w] for i in range(n)]
        for frame in frames:
            alpha=frame[:,:,3]
            assert alpha.max()>128 and alpha.min()==0
            assert not alpha[0].any() and not alpha[-1].any() and not alpha[:,0].any() and not alpha[:,-1].any()
        diff=[float(np.abs(frames[i].astype(float)-frames[(i+1)%n]).mean()) for i in range(n)]
        report['effects'].append({'key':asset['key'],'frames':n,'frameToFrameRgbaMean':diff,'wrapRelativeToMedian':diff[-1]/float(np.median(diff)),'motionAcceptance':'pending-author-review'})
for family,images in families.items():
    assert len(images)==2,family
    for a in images:
        for b in images:
            assert np.array_equal(a[:,0],b[:,-1]) and np.array_equal(a[0],b[-1]),family
assert len(families)==15,len(families)
assert len(report['tiles'])==32,len(report['tiles'])
assert len(report['effects'])==2
(base/'delivery-validation.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
print('PASS: 40 RGBA assets; 32 seamless tiles; 15 original-compatible families; 2 effect strips; original hashes unchanged.')
