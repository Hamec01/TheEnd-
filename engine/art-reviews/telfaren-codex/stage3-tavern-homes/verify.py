from pathlib import Path
import json,hashlib
from PIL import Image
import numpy as np
HERE=Path(__file__).resolve().parent
REPO=HERE.parents[3]
m=json.loads((HERE/'delivery/manifest.json').read_text('utf-8'))
source={c['key']:c for c in json.loads((HERE/'source-validation.json').read_text('utf-8'))}
assert len(m['assets'])==11
result=[]
for a in m['assets']:
    p=HERE/'delivery'/a['file'];assert hashlib.sha256(p.read_bytes()).hexdigest()==a['sha256']
    im=Image.open(p);assert im.mode=='RGBA' and im.size==(a['imageWidth'],a['imageHeight'])
    ar=np.array(im);alpha=ar[:,:,3]
    assert alpha.max()>=200 and (alpha==0).mean()>.04,a['key']
    assert not alpha[:12].any() and not alpha[-12:].any() and not alpha[:,:12].any() and not alpha[:,-12:].any(),a['key']
    assert not source[a['key']]['sourceClipped'],(a['key'],'source clipped')
    ref=REPO/a['reference'];assert hashlib.sha256(ref.read_bytes()).hexdigest()==a['referenceSha256'],ref
    result.append(dict(key=a['key'],size=im.size,rgba=True,sourceComplete=True,
        referenceUnchanged=True,transparentFraction=round(float((alpha==0).mean()),4),
        proposedVisibleWorldWidth=a['visibleWorldWidth'],artAcceptance='pending-author-review'))
assert sum(a['group']=='building' for a in m['assets'])==2
(HERE/'delivery-validation.json').write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding='utf-8')
print('PASS: 11 RGBA sprites, exactly 2 houses; full source silhouettes, transparent margins, hashes and unchanged references.')
