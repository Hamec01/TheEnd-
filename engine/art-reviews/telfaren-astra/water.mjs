import {pack,river,soil,tile,sheet,sprite} from './atlas.mjs'
if(process.argv.includes('river')){
let p=pack(river,'Песчаная река')
for(let [i,k] of 'ground_sand_water ground_sand_water_deep ground_river_sand ground_river_mud'.split(' ').entries())await p.put(k,await tile('river'+i),{tile:true,part:'ground'})
for(let [name,c,r,w,h,keys] of [['bars',2,3,512,192,'sandbar_1 sandbar_2 sandbar_3 sandbar_4 sandbar_5 sandbar_6'],['banks',1,4,384,128,'river_edge_1 river_edge_2 river_edge_3 river_edge_4'],['drift',3,3,236,168,'river_deadwood_1 river_deadwood_2 river_deadwood_3 river_reed_dry_1 river_reed_dry_2 river_reed_dry_3 river_bones_1 river_bones_2']]){
 let a=await sheet(name,c,r,100)
 for(let [i,key] of keys.split(' ').entries()){
 let size=name==='bars'?[512,486,462,326,284,469][i]:w
 await p.put(key,await sprite(a[i],size,h,6,false,false,102),{part:key.slice(0,-2)})
 }
}
p.finish(22)
}
if(process.argv.includes('soil')){
let p=pack(soil,'Земля для кистей')
for(let [i,k] of 'desert_dusk red_clay basalt salt bone_sand sand_glass'.split(' ').entries())await p.put('ground_'+k,await tile('soil'+i),{part:'ground',tile:true})
p.finish(6)
}
