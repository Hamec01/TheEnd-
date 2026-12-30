import {pack,mount,sheet,sprite,tile,source,crop,bounds} from './atlas.mjs'
let p=pack(mount,'Горы',{sand:{light:['#d9b98a','#c49a68','#b07f52','#9c6a48'],middle:['#8a5240','#744034','#61342f','#50302f'],shadow:['#43293a','#372331','#2b1c28','#1f151e']}})
let crowns=await sheet('crowns',2,2,92)
// Two high endings and two shallow backs. The four rows are not equal.
let page=await source('sources/ends.png')
let ends=[0,520,1010,1290].map((y,i)=>{
 let row=crop(page,0,y,page.width,[520,1010,1290,page.height][i]-y)
 let box=bounds(row,92)
 if(!box[1]||box[1]+box[3]>=row.height)throw Error('Missing margin on row '+i)
 return crop(row,...box)
})
let groups={peak:[(await sheet('summit0'))[0],crowns[0],crowns[2],crowns[1]],ridge:[...await sheet('ridge0',1,2),...await sheet('ridge1',1,2)],shoulder:await sheet('shoulders',2,2),spur:await sheet('spurs',2,2),end:ends.slice(0,2),back:ends.slice(2),crag:await sheet('crags',2,2),scree:await sheet('yellowgrit',2,4,96)}
for(let row of p.m.assets.filter(a=>a.biome==='rock')){
 let key=row.file.slice(0,-4).replace(/^rock_/,'sand_'),ground=row.role==='ground'
 let a=ground?await tile('gold'+key.split('_').at(-1)):await sprite(groups[row.role][Number(key.at(-1))-1],row.imageWidth,row.imageHeight,4,true,true,107)
 await p.put(key,a,{...row,biome:'sand',key,file:key+'.png',id:'mount_kit_v1_'+key,name:row.name.replace('Гранит','Песчаник'),tile:ground})
}
p.finish(34)
