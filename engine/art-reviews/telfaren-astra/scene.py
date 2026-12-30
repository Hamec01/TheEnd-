"""Lay out independent, movable layers in Asset Composer, with the original game token."""
from pathlib import Path
import base64, json, copy
from PIL import Image
root=Path(__file__).resolve().parent
load=lambda p: json.loads(p.read_text('utf-8'))
p=load(root.parent/'telfaren-redrock-prototype/native/asset-composer-project.json')
t=p['templates'][0]
e=p['entities'][0]
p['assets']={}
W,H=2016,1152
title='Тел’фарен · Каменистые места · 21 × 12 м'
key='telfaren-rock-field-preview'
desc='Проба кисти. Красная порода, две группы и клык. Чиби 211 пикселей.'
p.update(id=key+'-project',name=title,description=desc,activeEntityId=key)
t.update(id=key,name=title,description=desc,boneParts=[],previewWidth=W,previewHeight=H)
e.update(name=title,id=key,templateId=key)
e['licenseMeta']['source']='THE END · Telfaren rock-field preview and existing chibi modules'
t['bones'][0]['name']='Весь участок'
placements=[]
def add(key,path,x,y,title,w=None,h=None):
    im=Image.open(path)
    w,h=w or im.width,h or im.height
    if key not in p['assets']:
        p['assets'][key]=dict(id=key,name=title,mimeType='image/png',width=im.width,height=im.height,dataUri='data:image/png;base64,'+base64.b64encode(path.read_bytes()).decode())
    i=len(placements)
    part=key+'_'+str(i)
    bone=copy.deepcopy(t['bones'][0])
    bone.update(id='layer_'+str(i),name=title,parentId='root')
    bone['restPose'].update(tx=x-W/2,ty=y-H/2)
    t['bones'].append(bone)
    t['boneParts'].append(dict(id=part,boneId=bone['id'],content=dict(kind='raster',assetId=key),naturalWidth=w,naturalHeight=h,localX=0,localY=0,zOffset=i))
    placements.append(dict(layer=part,center=[x,y],size=[w,h]))
def stone(key,x,base,name):
    f=root/'parts'/('red_'+key+'.png')
    add('red_'+key,f,x,base+8-Image.open(f).height/2,name)
add('terrain',root/'sources/ground.png',1008,576,'Почва · песок и сухая трава',W,H)
stone('edge_1',1330,788,'Переход к траве')
stone('scree_1',700,552,'Щебень у глыбы')
stone('big_1',558,480,'Расколотая глыба')
stone('small_1',233,479,'Осколок в песке')
stone('pile_1',400,566,'Россыпь в песке')
stone('mid_1',1582,581,'Косой пласт')
stone('slab_1',1472,693,'Нависающие плиты')
stone('mid_2',1673,759,'Вросшие обломки')
stone('small_1',1183,706,'Осколок у плит')
stone('fang_1',478,1034,'Одинокий клык')
hero=root.parent/'telfaren-redrock-prototype/native/chibi/redrock-chibi-scale.png'
l,a,r,b=Image.open(hero).getchannel('A').getbbox()
scale=211/(b-a)
add('chibi',hero,971,787-(b-256)*scale,'Чиби · 2,2 м',512*scale,512*scale)
for f,doc in [('asset-composer-project.json',p),('placements.json',placements)]:
    (root/f).write_text(json.dumps(doc,ensure_ascii=False,indent=2)+'\n','utf-8')
print(len(placements),'layers',len(p['assets']),'assets')
