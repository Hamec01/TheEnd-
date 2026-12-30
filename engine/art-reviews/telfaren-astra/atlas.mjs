import fs from 'node:fs'
import {createRequire} from 'node:module'
import crypto from 'node:crypto'
import {fileURLToPath} from 'node:url'
process.chdir(fileURLToPath(new URL('.',import.meta.url)))
export const sharp=createRequire(process.env.TEMP+'/telfaren13/package.json')('sharp')
export const dest='../../assets/', mirror='D:/asset-composer/artifacts/asset-composer/public/asset-packs/'
export const read=f=>JSON.parse(fs.readFileSync(f,'utf8'))
export const save=(f,o)=>fs.writeFileSync(f,JSON.stringify(o,null,2)+'\n')
export const raw=({data,info:{width,height}})=>({data,width,height})
export const source=async f=>raw(await sharp(f).ensureAlpha().raw().toBuffer({resolveWithObject:true}))
export const image=i=>sharp(i.data,{raw:{width:i.width,height:i.height,channels:4}})
export const resize=async(i,w,h)=>raw(await image(i).resize(w,h,{fit:'fill'}).raw().toBuffer({resolveWithObject:true}))
export const blank=(width,height)=>({width,height,data:Buffer.alloc(width*height*4)})
export function crop(a,x,y,w,h){
 let b=blank(w,h)
 for(let r=0;r<h;r++)a.data.copy(b.data,r*w*4,(a.width*(y+r)+x)*4,(a.width*(y+r)+x+w)*4)
 return b
}
export function bounds(a,v=15){
 let x=a.width,y=a.height,X=-1,Y=-1
 for(let r=0;r<a.height;r++)for(let c=0;c<a.width;c++)if(a.data[(r*a.width+c)*4+3]>=v){x=Math.min(x,c);y=Math.min(y,r);X=Math.max(X,c);Y=Math.max(Y,r)}
 if(X<0)throw Error('blank sprite')
 return [x,y,X+1-x,Y+1-y]
}
function cuts(a,n,vertical){
 let size=vertical?a.height:a.width,counts=new Float64Array(size)
 for(let y=0;y<a.height;y++)for(let x=0;x<a.width;x++)counts[vertical?y:x]+=Math.max(0,a.data[4*(y*a.width+x)+3]-80)
 let ends=[0]
 for(let k=1;k<n;k++){
 let t=size*k/n,z=Math.round(t),min=Infinity
 for(let j=Math.ceil(t-size*.24/n);j<t+size*.24/n;j++){
 let score=counts[j-1]+counts[j]+counts[j+1]+Math.abs(t-j)*.01
 if(score<min){min=score;z=j}
 }
 ends.push(z)
 }
 return ends.concat(size)
}
export async function sheet(name,n=1,m=1,t=48){
 let a=await source('sources/'+name+'.png'),ys=cuts(a,m,true),out=[]
 for(let j=0;j<m;j++){
 let row=crop(a,0,ys[j],a.width,ys[j+1]-ys[j]),xs=cuts(row,n,false)
 for(let i=0;i<n;i++){
 let cell=crop(row,xs[i],0,xs[i+1]-xs[i],row.height),r=bounds(cell,t)
 if(Math.min(r[0],r[1],cell.width-r[0]-r[2],cell.height-r[1]-r[3])<=1) console.warn('Check boundary',name,j*n+i,r,cell.width,cell.height)
 out.push(crop(cell,...r))
 }
 }
 return out
}
export function clean(a,t=25){
 for(let k=3;k<a.data.length;k+=4)if(a.data[k]<t)a.data.fill(0,k-3,k+1)
 return a
}
export async function sprite(a,w,h,p=8,fixed=false,stretch=false,t=38){
 let s=Math.min((w-2*p)/a.width,(h-2*p)/a.height),W=stretch?w-2*p:Math.round(s*a.width),H=stretch?h-2*p:Math.round(s*a.height)
 let b=clean(await resize(a,W,H),t),z=blank(fixed?w:W+2*p,fixed?h:H+2*p)
 let x=(z.width-W)>>1,y=(z.height-H)>>1
 for(let j=0;j<H;j++)b.data.copy(z.data,4*((j+y)*z.width+x),4*j*W,4*(j+1)*W)
 return z
}
export function palette(a,kind='ash'){
 let z=blank(a.width,a.height),s=a.data,d=z.data
 let colors=kind==='grass'?['18191b','393632','54544a','797356','b6a36f','d6cb95']:['1f1a20','433c3c','5f554e','877868','b3a08a','e7d2b5']
 let tones=colors.map(c=>Buffer.from(c,'hex')),keys=[26,43,65,104,149,235]
 for(let k=0;k<s.length;k+=4){
 let v=s[k]*.235+s[k+1]*.65+s[k+2]*.115,i=0
 while(i<4&&v>keys[i+1])i++
 let t=(v-keys[i])/(keys[i+1]-keys[i])
 for(let l=0;l<3;l++)d[k+l]=Math.min(255,Math.max(0,Math.round(tones[i][l]*(1-t)+tones[i+1][l]*t)))
 d[k+3]=s[k+3]
 }
 return z
}
export function mix(d,k,s,l,t){
 let alpha=d[k+3]*(1-t)+s[l+3]*t
 for(let c=0;c<3;c++)d[k+c]=alpha?Math.round((d[k+c]*d[k+3]*(1-t)+s[l+c]*s[l+3]*t)/alpha):0
 d[k+3]=Math.round(alpha)
}
export const soft=t=>(t=Math.min(1,Math.max(0,t)),t*t*(3-2*t))
export async function tile(name){
 let a=await resize(await source('sources/'+name+'.png'),1152,1152)
 for(let axis=0;axis<2;axis++){
 let z=blank(axis?1024:1152,1024)
 for(let y=0;y<z.height;y++)for(let x=0;x<z.width;x++){
 let k=4*(y*z.width+x),u=(y+576)%1024,l=4*(x*a.width+u)
 a.data.copy(z.data,k,l,l+4)
 if(u<128)mix(z.data,k,a.data,l+4096,1-soft(u/127))
 }
 a=z
 }
 for(let j=0;j<1024;j++){
 a.data.copy(a.data,j*4096+4092,j*4096,j*4096+4)
 }
 a.data.copy(a.data,1023*4096,0,4096)
 return a
}
export function stripes(list){
 let a=list[0],z=Buffer.from(a.data)
 for(let b of list)for(let y=0;y<a.height;y++)for(let x=0;x<1024;x++){
 let u=x%256,delta=u<128?u:u-255
 if(Math.abs(delta)<28)mix(b.data,4*(y*1024+x),z,4*(y*1024+512+delta),1-soft(Math.abs(delta)/28))
 }
 return list
}
export const rock='rock-field-v1',pass='pass-kit-v1',ledge='ledge-kit-v1',mount='mountain-kit-v1',river='telfaren-river-v1',soil='telfaren-ground-v1',extra='telfaren-cliffs-v1'
export function pack(id,name,palettes={}){
 let dir=dest+id+'/',file=dir+'manifest.json',kit=[ledge,mount].includes(id)
 let m=kit?read(file):{schemaVersion:1,id,name:'THE END · Тел’фарен · '+name,pixelsPerMetre:id===rock?96:48,assets:[]}
 let existing=fs.existsSync(file)?read(file).assets:[]
 let only=process.argv.find(x=>x.startsWith('--only='))?.slice(7).split(',')
 if(kit)m.assets=m.assets.filter(a=>a.biome!==(id===mount?'sand':'redrock'))
 if(Object.keys(palettes).length)m.palettes={...m.palettes,...palettes}
 if(id===mount)m.name='THE END · Составные горы · Гранит и песчаный хребет'
 let made=[]
 fs.mkdirSync(dir,{recursive:true})
 return {m,async put(key,a,props={}){
 let f=key+'.png',w=a.width,h=a.height,ppm=props.pixelsPerMetre||m.pixelsPerMetre
 let original=existing.find(x=>x.file===f)
 if(only&&original&&!only.includes(key)){
   m.assets.push(original)
   made.push(f)
   return
 }
 if(!props.tile && !(id===rock && /^(red|ash)_(big_1|fang_1|slab_1|mid_1|mid_2|small_1|pile_1|scree_1|edge_1)$/.test(key))){
   const weight=key.includes('crack_2')?.55:key.endsWith('edge_4')?.70:.86
   const d=Buffer.from(a.data),row=4*w,u=Math.max(1,Math.round(Math.max(w,h)/400))
   for(let k=0;k<d.length;k+=4){
     if(!d[k+3])continue
     let edge=d[k+3]<128
     for(let r=1;r<=u&&!edge;r++)edge=Math.min(d[k+3-r*4],d[k+3+r*4],d[k+3-r*row],d[k+3+r*row])<128
     if(edge)for(let c=0;c<3;c++)d[k+c]=Math.round(d[k+c]*weight)
   }
   a={...a,data:d}
 }
 let buf=await image(a).png().toBuffer()
 let full=!!props.tile||kit||id===pass,r=full?[0,0,w,h]:bounds(a,1)
 let row={id:(id===mount?'mount_kit_v1':id.replaceAll('-','_'))+'_'+key,key,name:key.replaceAll('_',' '),group:id===pass?'passes':id===rock?'rocks':id===ledge?'ledges':'terrain',file:f,imageWidth:w,imageHeight:h,sourceRect:r,pivot:[r[2]/2,r[3]*.92],composerHeight:+(100*h/ppm).toFixed(3),worldWidth:+(w/ppm).toFixed(6),worldHeight:+(h/ppm).toFixed(6),pixelsPerMetre:ppm,collisionRadius:0,touchesCanvasEdge:!!props.tile,...props,sha256:crypto.createHash('sha256').update(buf).digest('hex')}
 if(m.assets.some(v=>v.id===row.id||v.file===row.file))throw Error('duplicate '+key)
 if(!fs.existsSync(dir+f)||!fs.readFileSync(dir+f).equals(buf))fs.writeFileSync(dir+f,buf)
 m.assets.push(row);made.push(f)
 },finish(n){
 if(made.length!==n)throw Error(id+' '+made.length+' expected '+n)
 save(file,m)
 let target=mirror+id+'/'
 fs.mkdirSync(target,{recursive:true})
 for(let f of m.assets.map(a=>a.file))if(!fs.existsSync(target+f)||made.includes(f)&&!fs.readFileSync(dir+f).equals(fs.readFileSync(target+f)))fs.copyFileSync(dir+f,target+f)
 fs.copyFileSync(file,target+'manifest.json')
 console.log(id,made.length,'of',m.assets.length)
 }}
}
