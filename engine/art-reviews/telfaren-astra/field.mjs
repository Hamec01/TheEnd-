import {pack,rock,source,sheet,sprite,palette,tile} from './atlas.mjs'
let p=pack(rock,'Каменистые места',{red:['#d08a5a','#a85a3a','#6e3127','#4b2325','#27151e'],ash:['#b3a08a','#877868','#5f554e','#433c3c','#1f1a20']})
let assets={}
for(let k of 'big_1 fang_1 slab_1 mid_1 mid_2 small_1 pile_1 scree_1 edge_1'.split(' '))assets[k]=await source('parts/red_'+k+'.png')
let sizes={big:[896,640],fang:[288,576],slab:[576,256],mid:[320,256],small:[144,128],pile:[448,256],scree:[448,224],edge:[640,176],crack:[448,224]}
let rows=[
 ['giants',2,2,'big_2 big_3 big_4 fang_2'],['plates',2,2,'slab_2 slab_3 slab_4 mid_3'],['medium',2,2,'fang_3 mid_4 mid_5 mid_6'],['small',3,3,'small_2 small_3 small_4 small_5 small_6 small_7 - small_8'],['rubble',2,2,'pile_2 pile_3 pile_4 scree_2'],['chips',2,2,'scree_3 scree_4 scree_5 scree_6'],['bands',1,3,'edge_2 edge_3 edge_4'],['fissures',1,3,'crack_1 crack_2 crack_3']]
for(let [n,c,r,s] of rows){
 let a=await sheet(n,c,r,n==='fissures'?176:65)
 for(let [i,k] of s.split(' ').entries())if(k!=='-')assets[k]=await sprite(a[i],...sizes[k.split('_')[0]],8,false,false,n==='fissures'?160:58)
}
for(let biome of ['red','ash'])for(let k of Object.keys(assets).sort()){
 let part=k.split('_')[0]
 await p.put(biome+'_'+k,biome==='red'?assets[k]:palette(assets[k]),{biome,part})
}
let a=await sheet('decor',3,3,68)
for(let [i,k] of 'dry_bush_1 dry_bush_2 dry_bush_3 ribs_1 ribs_2 relic_1 relic_2 relic_3'.split(' ').entries())
 await p.put(k,await sprite(a[i],...([i<3?[192,160]:i<5?[448,256]:[160,160]][0]),8,true,false,65),{part:k.slice(0,-2)})
let soil=await tile('groundrock')
for(let [biome,z] of [['red',soil],['ash',palette(soil)],['sand',await tile('groundsand')]])await p.put('ground_rock_'+biome,z,{part:'ground',biome,pixelsPerMetre:48,tile:true,group:'terrain'})
p.finish(95)
