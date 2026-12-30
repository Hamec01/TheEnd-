import {pack,ledge,extra,source,resize,clean,blank,sheet,stripes,sprite,crop,soft,mix} from './atlas.mjs'
let p=pack(ledge,'Уступы',{redrock:{light:['#d08a5a','#bd6f45','#a85a3a','#964a32'],middle:['#823c2b','#6e3127','#5c2925','#4b2325'],shadow:['#3d1f29','#321a24','#27151e','#1c1017']}})
async function put(part,i,a,more={}){
 let h=a.height,w=a.width,key='redrock_'+part+(more.side?'_'+more.side:'')+(more.height?'_'+more.height:'')+(i?'_'+i:'')
 let foot=part==='hang'?.04:.92
 await p.put(key,a,{part,biome:'redrock',propKind:'rock',...(!more.tile?{foot,pivot:[w/2,h*foot]}:{}),...more})
}
let walls=await Promise.all([0,1,2].map(n=>source('sources/wall'+n+'.png'))),ends=await sheet('caps',2,2)
for(let [n,[height,h,joint,width]] of [['low',72,58,192],['mid',136,120,252],['high',256,240,384],['tall',520,480,732]].entries()){
 let top=(h-joint)/2,panels=[]
 for(let a of walls){
 let H=Math.min(a.height,Math.round(a.width*h/1024)),b=await resize(crop(a,0,Math.floor((a.height-H)*[.22,.44,.74,0][n]),a.width,H),1024,h)
 for(let y=0;y<h;y++)for(let x=0;x<1024;x++){
 let k=4*(y*1024+x),shade=.61+.39*soft(y/(h*.17))
 for(let i=0;i<3;i++)b.data[k+i]*=shade
 b.data[k+3]*=soft(y/top)*soft((h-y-1)/top)
 }
 panels.push(clean(b,13))
 }
 for(let [i,b] of stripes(panels).entries())await put('face',i+1,b,{height,tile:true,edge:top/h,pivot:[512,top]})
 for(let [i,c] of ends.entries()){
 let left=i%2===0,w=width-(i>1?12:0),s=await sprite(c,w,h+8,4,true,true,76),side=left?'left':'right'
 for(let y=0;y<h;y++)for(let x=0;x<w/4;x++){
 let k=4*((y+4)*w+(left?w-5-x:4+x)),l=4*(y*1024+(left?1023-x:x))
 mix(s.data,k,panels[0].data,l,1-soft(x/(w*.23)))
 }
 await put('end',1+(i>>1),clean(s,114),{height,side,joint,jointTop:top+4,sourceRect:[4,4,w-8,h],pivot:[left?w-9:1,top],foot:(joint+top+4)/(h+8)})
 }
}
let lips=await sheet('fringes',1,4),aprons=await sheet('aprons',1,3)
for(let [index,[part,h,y]] of [['lip',96,51],['back_lip',48,23],['foot',128,28],['skirt',384,36]].entries()){
 let list=[]
 for(let i=0;i<3;i++){
 let a=index===3?aprons[i]:lips[index],x=Math.floor(a.width*(index===3?.09:[.06,.31,.52][i])),w=Math.floor(a.width*(index===3?.82:.4))
 let b=await resize(crop(a,x,0,w,a.height),1024,h)
 for(let j=0;j<h;j++)for(let l=0;l<1024;l++)b.data[4*(j*1024+l)+3]*=index<2?soft(j/18):soft((h-j-1)/22)
 list.push(clean(b,13))
 }
 for(let [i,b] of stripes(list).entries())await put(part,i+1,b,{tile:true,edge:y/h,pivot:[512,y]})
}
let accents=await sheet('accents',3,3,100),rocks=await sheet('medium',2,2),stones=await sheet('small',3,3),plates=await sheet('plates',2,2)
for(let i=0;i<4;i++)await put('outcrop',i+1,await sprite([plates[3],...rocks.slice(1)][i],252,241,4,false,false,80))
for(let i=0;i<3;i++){
 await put('hang',i+1,await sprite(accents[i],188,124,4,false,false,117))
 await put('boulder',i+1,await sprite(stones[2*i+1],160,128,4,false,false,85))
}
let paths=await sheet('paths',2,2),sides=await sheet('sidepaths',1,2),stairs=await sheet('stairs',3,1),towers=await sheet('needles',4,1)
for(let i=0;i<4;i++){
 let height=i<2?'mid':'high'
 await put('ramp',i%2+1,await sprite(paths[i],i<2?384:576,i<2?224:384,4,true,true,85),{height})
 await put('pillar',i+1,await sprite(towers[i],288,672,4,false,false,88))
 if(i<2)await put('ramp_side',1,await sprite(sides[i],i?960:576,i?384:224,4,true,true,85),{height:i?'high':'mid'})
 if(i<3)await put('stairs',1,await sprite(stairs[i],224,[160,280,540][i],4,true,true,85),{height:['mid','high','tall'][i]})
}
for(let [i,a] of [7,3,8,4,5,6].entries())await put('top',i+1,await sprite(accents[a],256,192,4,false,false,100))
let arc=await sprite((await sheet('archway'))[0],768,528,5,true,true,82)
for(let front of [true,false]){
 let z=blank(768,528)
 for(let y=0;y<528;y++)for(let x=0;x<768;x++){
 let k=4*(y*768+x)
 if(front?x<388:x>=383)arc.data.copy(z.data,k,k,k+4)
 }
 await put(front?'arch_front':'arch_back',null,z,{pivot:[384,496]})
}
p.finish(71)
let q=pack(extra,'Отдельные скалы')
for(let [i,a] of (await sheet('special',3,1)).entries())await q.put('desert_pillar_'+(i+1),await sprite(a,192,576,4,true,true,80),{part:'pillar'})
for(let [i,a] of (await sheet('maze',2,2)).entries())await q.put('labyrinth_wall_'+['straight','corner','end','cross'][i],await sprite(a,384,336,4,true,true,80),{part:'wall'})
q.finish(7)
