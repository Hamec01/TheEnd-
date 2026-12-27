from pathlib import Path
import json,subprocess
engine=Path(__file__).resolve().parents[2]
result=None
names=dict(soil='Земля',sand='Песок',stone='Камень',snow='Снег')
out=engine/'art-reviews/leap-terrains';out.mkdir(parents=True,exist_ok=True)
for material,name in names.items():
    folder=engine/'art-reviews'/('leap-'+material)
    p=json.loads((folder/'asset-composer-project.json').read_text('utf-8').replace('leap_grass','leap_'+material))
    for e in p['entities']:e['name']=name+' · '+e['name']
    for c in p['animationClips']:c['label']=name+' · '+c['label']
    if result is None:result=p
    else:
        for key in ['templates','entities','animationClips']:result[key]+=p[key]
        result['assets'].update(p['assets'])
    subprocess.run(['ffmpeg','-v','error','-y','-framerate','18','-i',str(folder/'motion/%03d.png'),'-c:v','libwebp_anim','-quality','83','-loop','0',str(folder/'preview.webp')],check=True)
result['name']='THE END · Прыжок веры · четыре земли'
used={s['itemId'] for e in result['entities'] for s in e['slots'] if s.get('itemId')}
result['items']=[i for i in result['items'] if i['id'] in used]
needed=json.dumps([result['templates'],result['items']],ensure_ascii=False)
result['assets']={key:a for key,a in result['assets'].items() if json.dumps(key,ensure_ascii=False) in needed}
(out/'asset-composer-project.json').write_text(json.dumps(result,ensure_ascii=False,separators=(',',':')),'utf-8')
print('Merged 4 terrain pairs,8 actors,8 clips;',len(result['assets']),'embedded assets')
