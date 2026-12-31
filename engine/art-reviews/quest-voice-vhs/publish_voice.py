"""Copy the existing completed recordings into the runtime pack; no generation."""
from pathlib import Path
import hashlib
import json

here = Path(__file__).resolve().parent
manifest = json.loads((here / 'manifest.json').read_text(encoding='utf8'))
out = here.parents[1] / 'assets/quest-voice-v1'
out.mkdir(parents=True, exist_ok=True)
for clip in manifest['clips']:
    source = here / clip['file']
    assert hashlib.sha256(source.read_bytes()).hexdigest() == clip['wavSha256']
    target = out / clip['file']
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_bytes(source.read_bytes())
manifest['integrationStatus'] = 'connected_by_user_request; listening_not_verified'
(out / 'manifest.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding='utf8')
(here / 'manifest.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding='utf8')
print('Published existing voice lines:', len(manifest['clips']))
