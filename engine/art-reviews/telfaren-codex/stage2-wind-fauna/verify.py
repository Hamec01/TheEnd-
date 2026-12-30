from pathlib import Path
import json,hashlib
from PIL import Image,ImageOps
import numpy as np
HERE=Path(__file__).resolve().parent
manifest=json.loads((HERE/'delivery/manifest.json').read_text('utf-8'))
by={a['key']:a for a in manifest['assets']}
report={'assets':len(by),'effects':[],'animals':[],'props':[]}
for key,a in by.items():
    p=HERE/'delivery'/a['file'];assert hashlib.sha256(p.read_bytes()).hexdigest()==a['sha256']
    im=Image.open(p);assert im.mode=='RGBA' and im.size==(a['imageWidth'],a['imageHeight'])
    if a['kind']=='prop':
        ar=np.array(im);assert im.size==(256,256)
        assert not ar[0,:,3].any() and not ar[-1,:,3].any() and not ar[:,0,3].any() and not ar[:,-1,3].any()
        report['props'].append(key);continue
    w,h,n=a['frameWidth'],a['frameHeight'],a['frames']
    assert im.size==(w*n,h)
    frames=[np.array(im.crop((i*w,0,(i+1)*w,h))) for i in range(n)]
    alpha=[]
    for frame in frames:
        aa=frame[:,:,3];alpha.append(int(aa.sum()))
        assert not aa[0].any() and not aa[-1].any(),key
        if a.get('tileX'):
            assert np.array_equal(frame[:,0],frame[:,-1]),key
        else:
            assert not aa[:,0].any() and not aa[:,-1].any(),key
    differences=[float(np.abs(frames[i].astype(float)-frames[(i+1)%n]).mean()) for i in range(n)]
    if a['kind']=='effect':
        assert max(alpha)>0
        if key=='sand_gust':assert alpha[-1]==0 and not a['loop']
        report['effects'].append(dict(key=key,frames=n,alphaMass=alpha,rgbaFrameDifferences=differences,
            horizontalSeam='exact RGBA' if a.get('tileX') else 'not required',artAcceptance='pending'))
    elif a['direction']=='right':
        assert a['pivot']==[256,336] and a['pixelsPerMetre']==384
        assert n==8 and (w,h)==(512,384)
        left=Image.open(HERE/'delivery'/by[key.replace('-right','-left')]['file'])
        for i in range(n):assert np.array_equal(np.array(ImageOps.mirror(Image.fromarray(frames[i],'RGBA'))),np.array(left.crop((i*w,0,(i+1)*w,h))))
        report['animals'].append(dict(key=key,frames=8,mirrorExact=True,fixedCameraScale=a['scale']))
assert len(report['effects'])==6
assert len(report['props'])==3
assert len(report['animals'])==2
assert len(by)==13
source=json.loads((HERE/'source-validation.json').read_text('utf-8'))
report['sourceCellsTouchingEdges']=[d for d in source if d['sourceClipped']]
(HERE/'delivery-validation.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
print('PASS: 6 wind effects, 3 tumbleweeds, viper idle/walk RIGHT+LEFT; RGBA margins, frame sizes, mirrors, storm seam and gust fade checked.')
print('Source cells touching edges:',len(report['sourceCellsTouchingEdges']))
