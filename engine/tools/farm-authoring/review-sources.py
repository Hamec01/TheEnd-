from pathlib import Path
from PIL import Image,ImageDraw
import json
here=Path(__file__).parent;engine=here.parents[1];review=engine/'art-reviews/farm-actions';review.mkdir(parents=True,exist_ok=True)
jobs={}
for p in sorted((here/'selected').glob('*.json'),key=lambda p:('correction' in p.name,len(p.name),p.name)):
    j=json.loads(p.read_text('utf-8'));jobs[(j['id'],j['action'])]=j
for action in sorted({a for _,a in jobs}):
    group=[j for j in jobs.values() if j['action']==action]
    board=Image.new('RGB',(1024,len(group)*276),'#344037');draw=ImageDraw.Draw(board)
    for row,j in enumerate(group):
        source=Path(j['source'])
        if not source.exists():source=engine/'assets/chibi-farm-v1/sources'/f'{j["id"]}-{j["action"]}.png'
        im=Image.open(source).convert('RGBA').resize((512,256),Image.Resampling.LANCZOS)
        board.paste(im,(0,row*276),im);draw.text((540,row*276+20),j['id']+' '+action,fill='white')
    board.save(review/f'source-{action}.jpg',quality=93)
print('Reviewed source count:',len(jobs))
