from pathlib import Path
import json,re,sys
engine=Path(__file__).resolve().parents[2];here=Path(__file__).parent
page=(engine/'docs/materials/index.html').read_text('utf-8');block=re.search(r'^<script[^>]+id="pictures"[^>]*>(.*?)</script>',page,re.M|re.S)[1]
rows={x[1].strip():[v.strip() for v in x] for line in block.splitlines() if re.match(r'^\[[ x]\]',line) for x in [line.split('|') ]}
specs=[
 ('dog_mutt','Дворняга',256,.75,1.2,'dog','Shaggy spotted village mongrel dog, cream/white chest and muzzle, irregular brown patches, ONE ear floppy and one semi-erect, curled ring tail. Real canine anatomy and four stout paws; no collar.'),
 ('cat_tabby','Полосатая кошка',384,.45,.8,'cat','Grey-brown TABBY CAT with clear dark stripes, white chest, compact feline muzzle, amber eyes, long cat tail. Real cat anatomy, four soft paws, not a fox or dog.'),
 ('hen_brown','Рыжая курица',384,.5,.5,'hen','Rusty brown domestic HEN with a SMALL red comb and short modest tail, two scaly feet, layered brown feather detail, natural chicken beak and eye. Not rooster, no long sickle tail or spurs.'),
 ('rooster_red','Рыжий петух',384,.7,.65,'rooster','Mature ROOSTER: fiery copper/red neck hackles, deep black-green curved SICKLE tail feathers, large red comb and wattles, two strong scaly legs and visible spurs. Powerful compact domestic bird, not hen.'),
 ('cow_spotted','Пятнистая корова',128,1.5,2.5,'cow','Black-and-white spotted domestic COW, heavy barrel and broad bovine muzzle, short horns, visible UDDER, small bronze bell on leather neck strap. Four cloven hooves, long tufted tail. Not bull.'),
 ('pig_pink','Розовая свинья',192,.9,1.5,'pig','Domestic PINK PIG with a few dry muddy smears on flanks, round barrel, floppy ears, broad pig snout and curly hook tail, four short legs and cloven hooves. No tusks, NO coarse boar bristles, not a wild boar.'),
 ('sheep_white','Белая овца',192,1,1.4,'sheep','Domestic SHEEP with thick textured dirty cream-white wool fleece, dark charcoal face and lowerlegs, two ears, four cloven hooves, short tail. NO horns, not ram. Natural gentle yet alert expression, no smile.'),
]
result=[]
for key,name,ppm,height,length,kind,description in specs:
 actions=[r[len(key)+1:] for r in rows if r.startswith(key+'_')]
 if not actions:continue
 openActions=[a for a in actions if rows[key+'_'+a][0]=='[ ]']
 result.append(dict(id=key,name=name,pixelsPerMetre=ppm,heightMetres=height,lengthMetres=length,bones='bones_'+kind,kind=kind,description=description,actions=actions,openActions=openActions))
(here/'species.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n','utf-8')
sys.stdout.reconfigure(encoding='utf-8');print('First farm batch:',[(s['id'],len(s['actions'])) for s in result])
