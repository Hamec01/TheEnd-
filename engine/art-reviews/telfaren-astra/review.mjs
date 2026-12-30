import fs from 'node:fs'
import {read,save,mount,soil,rock,ledge,pass,dest,sharp} from './atlas.mjs'
let base=read('asset-composer-project.json'),project,t,W,H
function start(name,w,h){
 W=w;H=h;project={...base,id:name+'-project',name,description:'Тел’фарен · Проверка набора на карте',entities:[],templates:[],assets:{}}
}
function scene(id,name){
 t=structuredClone(base.templates[0])
 Object.assign(t,{id,name,previewWidth:W,previewHeight:H,description:name,bones:t.bones.slice(0,1),boneParts:[]})
 let e=structuredClone(base.entities[0])
 Object.assign(e,{id,name,templateId:id})
 project.templates.push(t);project.entities.push(e)
 project.activeEntityId=project.entities[0].id
}
function add(pack,key,x,bottom,w,h){
 let id=key,name=key.replaceAll('_',' '),i=t.boneParts.length
 if(!project.assets[id]){
 let f=pack?dest+pack+'/'+key+'.png':key==='chibi'?'../telfaren-redrock-prototype/native/chibi/redrock-chibi-scale.png':'sources/ground.png'
 let data=fs.readFileSync(f)
 project.assets[id]={id,name,mimeType:'image/png',dataUri:'data:image/png;base64,'+data.toString('base64'),width:data.readUInt32BE(16),height:data.readUInt32BE(20)}
 }
 w??=project.assets[id].width;h??=project.assets[id].height
 let b=structuredClone(t.bones[0])
 Object.assign(b,{id:'layer_'+i,name,parentId:'root'})
 Object.assign(b.restPose,{tx:x-W/2,ty:bottom-h/2-H/2})
 t.bones.push(b);t.boneParts.push({id:id+'_'+i,boneId:b.id,content:{kind:'raster',assetId:id},naturalWidth:w,naturalHeight:h,localX:0,localY:0,zOffset:i})
}
function hero(x,y,n=107){let s=n/442;add(null,'chibi',x,y+41*s,512*s,512*s)}
function sand(id,title){
 scene(id,title)
 for(let y=1024;y<=H;y+=1024)for(let x=512;x<W;x+=1024)add(soil,'ground_desert_dusk',x,y)
}
function chain(list){for(let [k,x,y] of list)add(mount,'sand_'+k,x,y)}
if(process.argv.includes('make')){
 start('rock-variations',2016,1152)
 for(let [i,points] of [
 [['edge_1',730,902],['mid_1',414,457],['slab_1',561,615],['small_1',811,565],['fang_1',1380,592],['big_1',1540,866],['scree_1',1450,939],['pile_1',1141,891],['mid_2',1731,948]],
 [['scree_1',956,624],['big_1',1043,551],['pile_1',1264,646],['mid_2',693,635],['slab_1',442,951],['small_1',663,1000],['edge_1',1662,937],['fang_1',1758,849],['mid_1',1588,911]]
 ].entries()){
 scene('rock-'+(i+2),'Камни · '+(i+2))
 add(null,'terrain',1008,1152,W,H)
 for(let [key,x,y] of points)add(rock,'red_'+key,x,y+8)
 hero(i?1100:803,i?931:711,211)
 }
 save('rock-variations.json',project)
 start('telfaren-sand',3072,2048)
 sand('ridge','Песчаный хребет')
 chain([['back_1',2120,979],['end_1',485,1140],['ridge_1',1005,1151],['ridge_3',2020,1169],['peak_1',1356,1320],['end_2',2540,1290],['shoulder_2',1962,1455],['spur_1',838,1448],['scree_1',1790,1476],['crag_1',2135,1522],['scree_3',643,1521]])
 hero(1324,1635)
 sand('island','Одинокая гора')
 chain([['back_1',1225,1085],['peak_3',1429,1376],['end_2',2058,1371],['spur_3',1356,1501],['scree_6',2010,1440],['crag_2',1013,1457]])
 hero(1840,1587)
 sand('horseshoe','Подкова')
 chain([['back_1',1450,688],['ridge_3',1489,856],['shoulder_3',886,1047],['shoulder_1',2156,1069],['spur_2',733,1350],['end_2',2387,1395],['crag_2',724,1580],['crag_4',2215,1587],['scree_4',2420,1607],['scree_7',796,1618]])
 hero(1541,1311)
 sand('cliff','Красные уступы и подъём')
 for(let [k,x,y] of [['face_high_1',1536,899],['end_left_high_1',842,903],['end_right_high_2',2224,903],['lip_2',1536,690],['top_2',1304,650],['top_3',1908,656],['foot_1',1536,991],['stairs_high_1',1660,921],['face_high_2',1024,1330],['face_high_3',2048,1330],['end_left_high_2',338,1334],['end_right_high_1',2740,1334],['lip_1',1024,1120],['lip_3',2048,1120],['foot_2',1024,1423],['foot_3',2048,1423],['stairs_high_1',1300,1350],['hang_1',868,1208],['outcrop_2',2280,1363],['boulder_2',2406,1408]])add(ledge,'redrock_'+k,x,y)
 for(let [k,x,y] of [['boulder_2',1033,677],['boulder_3',2043,672],['outcrop_3',1031,988],['boulder_2',939,996],['outcrop_1',2034,990],['boulder_1',2120,1005],['boulder_3',515,1114],['boulder_2',2563,1111],['outcrop_4',526,1426],['boulder_1',420,1435],['outcrop_3',2567,1419],['boulder_3',2663,1436]])add(ledge,'redrock_'+k,x,y)
 hero(1300,1260)
 add(pass,'sand_marker_2',1092,1415)
 sand('fixed','Исправленные детали на тёмном песке')
 chain([['back_1',925,932],['end_2',2090,1240]])
 hero(1465,1280)
 save('telfaren-sand.json',project)
}
if(process.argv.includes('preview'))for(let name of ['rock-variations','telfaren-sand'])for(let t of read(name+'.json').templates){
 let w=t.previewWidth,h=t.previewHeight
 let f='temp-review/'+t.id+'.png'
 if(fs.existsSync(f))await sharp(f).extract({left:0,top:w-h,width:w,height:h}).resize(1248).jpeg({quality:93}).toFile(t.id+'.jpg')
}
