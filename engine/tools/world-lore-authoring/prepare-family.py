"""Validate complete source margins before independent native framing/review."""
from pathlib import Path
from PIL import Image
import argparse,json,subprocess,shutil
engine=Path(__file__).resolve().parents[2];here=Path(__file__).parent;out=engine/'art-reviews/world-lore-v1'
parser=argparse.ArgumentParser();parser.add_argument('family',choices=['tree','node','flora','all']);args=parser.parse_args()
queue=json.loads((here/'queue.json').read_text('utf-8'));good=[];bad=[];missing=[]
for j in queue:
    prefix=j['id'].split('_')[0]
    if args.family!='all'and not(prefix==args.family or args.family=='flora'and prefix not in ['vein','tree','node']):continue
    f=out/'sources'/(j['id']+'.png')
    if not f.exists()or not(here/(j['id']+'.json')).exists():missing.append(j['id']);continue
    im=Image.open(f);b=im.getchannel('A').point(lambda a:255 if a>24 else 0).getbbox()if im.mode=='RGBA'else None
    okay=b and min(b[0],b[1],im.width-b[2],im.height-b[3])>2
    if okay:good.append(j['id'])
    else:bad.append(dict(id=j['id'],size=list(im.size),bounds=b))
report=dict(family=args.family,good=good,bad=bad,missing=missing);(out/(args.family+'-sources.json')).write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n','utf-8');print('Source validation',args.family,'good',len(good),'bad',bad,'missing',len(missing),flush=True)
if good:
    for action in ['prepare','project']:subprocess.run(['python','-X','utf8',str(here/'workflow.py'),action,*good],check=True)
    shutil.copy2(out/'native/asset-composer-project.json',out/'native'/(args.family+'-project.json'))
    subprocess.run(['python','-X','utf8',str(here/'boards.py')],check=True)
