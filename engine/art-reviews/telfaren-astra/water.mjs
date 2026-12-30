import {pack,river,soil,tile,sheet,sprite} from './atlas.mjs'
// Match the brush's base colour and compensate broad exposure drift in
// both directions. Wrap the measurement window over the tile boundaries.
function dusk(a){
 const {data:d,width:n}=a
 for(let c=0;c<3;c++){
   const x=new Float64Array(n), y=new Float64Array(n)
   let mean=0
   for(let j=0;j<n;j++)for(let i=0;i<n;i++){
     let v=d[(j*n+i)*4+c]/n
     x[i]+=v;y[j]+=v;mean+=v/n
   }
   const correction=b=>b.map((_,i)=>{
     let v=0
     for(let q=-23;q<=23;q++)v+=b[(i+n+q)%n]*(24-Math.abs(q))/576
     return v-mean
   })
   let dx=correction(x),dy=correction(y)
   for(let j=0;j<n;j++)for(let i=0;i<n;i++){
     let k=(j*n+i)*4+c
     d[k]=Math.round(d[k]+[106,61,48][c]-mean-dx[i]-dy[j])
   }
 }
 for(let j=0;j<n;j++)d.copy(d,(j*n+n-1)*4,j*n*4,j*n*4+4)
 d.copy(d,(n-1)*n*4,0,n*4)
 return a
}
if(process.argv.includes('river')){
let p=pack(river,'Песчаная река')
for(let [i,k] of 'ground_sand_water ground_sand_water_deep ground_river_sand ground_river_mud'.split(' ').entries())await p.put(k,await tile('river'+i),{tile:true,part:'ground'})
for(let [name,c,r,w,h,keys] of [['bars',2,3,512,192,'sandbar_1 sandbar_2 sandbar_3 sandbar_4 sandbar_5 sandbar_6'],['banks',1,4,384,128,'river_edge_1 river_edge_2 river_edge_3 river_edge_4'],['drift',3,3,236,168,'river_deadwood_1 river_deadwood_2 river_deadwood_3 river_reed_dry_1 river_reed_dry_2 river_reed_dry_3 river_bones_1 river_bones_2']]){
 let a=await sheet(name,c,r,100)
 for(let [i,key] of keys.split(' ').entries()){
 let size=name==='bars'?[512,486,462,326,284,469][i]:w
 let art=await sprite(a[i],size,h,6,false,false,102)
 if(key.startsWith('river_reed'))for(let k=3;k<art.data.length;k+=4)
   art.data[k]=Math.min(255,art.data[k]*1.65)
 await p.put(key,art,{part:key.slice(0,-2)})
 }
}
p.finish(22)
}
if(process.argv.includes('soil')){
let p=pack(soil,'Земля для кистей')
for(let [i,k] of 'desert_dusk red_clay basalt salt bone_sand sand_glass'.split(' ').entries())await p.put('ground_'+k,i?await tile('soil'+i):dusk(await tile('evening')),{part:'ground',tile:true})
p.finish(6)
}
