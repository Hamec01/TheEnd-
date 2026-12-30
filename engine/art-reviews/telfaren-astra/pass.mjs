import {pack,pass,source,sheet,sprite,palette,resize,stripes,crop,clean,soft} from './atlas.mjs'
let p=pack(pass,'Проходы',{sand:['#d08a5a','#a85a3a','#6e3127','#4b2325','#27151e'],rock:['#b3a08a','#877868','#5f554e','#433c3c','#1f1a20'],grass:['#b6a36f','#797356','#54544a','#393632','#18191b']})
let a=await sheet('paths',2,2),e=await sheet('entrance',2,2),t=await sheet('treads',2,2,96),u=await sheet('markers',4,1),v=await sheet('small',3,3),bands=await sheet('bands',1,3),fringe=await sheet('fringes',1,4)
let z={}
for(let i=0;i<4;i++){
 let n=i%2+1
 z['ramp_'+(i<2?'mid':'high')+'_'+n]=await sprite(a[i],...(i<2?[384,224]:[576,384]),4,true,true)
 z['mouth_'+(i%2?'right':'left')+'_'+(1+(i>>1))]=await sprite(e[i],288,336,4,true,true)
 z['tread_'+(i+1)]=await sprite(t[i],384,192,6,true,true,64)
}
let sides=[]
for(let [i,b] of [bands[2],fringe[2],fringe[3]].entries()){
 let k=Math.floor(b.width*.08),s=await resize(crop(b,k,0,b.width-2*k,b.height),1024,96)
 for(let y=0;y<96;y++)for(let x=0;x<1024;x++)s.data[4*(y*1024+x)+3]*=soft((96-y)/24)
 sides.push(s)
 z['fallen_'+(i+1)]=await sprite(v[[6,8,2][i]],192,128,6,true)
}
stripes(sides).forEach((a,i)=>z['side_'+(i+1)]=a)
for(let biome of ['sand','rock','grass']){
 for(let i=0;i<2;i++)z['marker_'+(i+1)]=await sprite(u[i+(biome==='sand'?0:2)],96,144,4,true)
 for(let [k,s] of Object.entries(z)){
 let part=k.slice(0,-2),tile=part==='side'
 let b=biome==='sand'||part==='marker'?s:palette(s,biome==='grass'&&/tread|ramp|side/.test(part)?'grass':'ash')
 await p.put(biome+'_'+k,b,{part,biome,tile,propKind:'rock',...(tile?{edge:.5,pivot:[512,48]}:{})})
 }
}
p.finish(60)
