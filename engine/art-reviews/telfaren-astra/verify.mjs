import {rock,pass,ledge,mount,soil,river,extra,source,dest,mirror,read,save,sharp} from './atlas.mjs'
import {createHash} from 'node:crypto'
import fs from 'node:fs'
import assert from 'node:assert/strict'
let audit={counts:{},tiles:0,strips:0,matches:0},joints=new Map(),alpha=new Map()
function equal(a,b,msg){assert(a.equals(b),msg)}
for(let [id,count] of [[rock,95],[pass,60],[ledge,71],[mount,34],[soil,6],[river,22],[extra,7]]){
 let prefix=id+'/',file=prefix+'manifest.json'
 equal(fs.readFileSync(dest+file),fs.readFileSync(mirror+file),file)
 let rows=read(dest+file).assets.filter(a=>id===mount?a.biome==='sand':id===ledge?a.biome==='redrock':true)
 assert.equal(rows.length,count)
 assert.equal(new Set(rows.map(a=>a.id)).size,count)
 audit.counts[id]=count
 for(let a of rows){
 let f=prefix+a.file,buf=fs.readFileSync(dest+f)
 equal(buf,fs.readFileSync(mirror+f),f)
 assert.equal(createHash('sha256').update(buf).digest('hex'),a.sha256,f)
 let {data:d,width:w,height:h}=await source(dest+f)
 assert.equal(w,a.imageWidth,f);assert.equal(h,a.imageHeight,f)
 if(a.tile&&[pass,ledge].includes(id)){
 let group=a.file.slice(0,-6)
 for(let x=0;x<1024;x+=256){
 let band=Buffer.alloc(h*4)
 for(let y=0;y<h;y++){
 let k=4*(y*w+x)
 d.copy(band,y*4,k,k+4)
 equal(d.subarray(k,k+4),d.subarray(k+1020,k+1024),f+' quarter '+x)
 }
 if(joints.has(group))equal(joints.get(group),band,f+' seam')
 else joints.set(group,band)
 }
 audit.strips++
 }else if(a.tile){
 assert.equal(w,1024);assert.equal(h,1024)
 equal(d.subarray(0,w*4),d.subarray(-w*4),f+' horizontal seam')
 for(let j=0;j<h;j++){let k=j*w*4;equal(d.subarray(k,k+4),d.subarray(k+w*4-4,k+w*4),f+' vertical seam')}
 audit.tiles++
 }else if(id===rock&&a.biome){
 let mask=await sharp(buf).extractChannel(3).raw().toBuffer(),key=a.file.slice(4)
 if(a.biome==='red')alpha.set(key,mask)
 else{equal(alpha.get(key),mask,key);audit.matches++}
 }
 }
}
assert.equal(audit.matches,42)
let file=dest+soil+'/ground_desert_dusk.png'
let s=await source(file),cols=new Float64Array(32),rows=new Float64Array(32)
for(let y=0;y<1024;y++)for(let x=0;x<1024;x++){
 let k=(y*1024+x)*4,v=(s.data[k]+s.data[k+1]+s.data[k+2])/(3*32*1024)
 cols[x>>5]+=v;rows[y>>5]+=v
}
audit.duskSpread={columns:Math.max(...cols)-Math.min(...cols),rows:Math.max(...rows)-Math.min(...rows)}
assert(Math.max(...Object.values(audit.duskSpread))<1)
let cell=await sharp(file).resize(224).png().toBuffer()
await sharp({create:{width:1120,height:896,channels:3,background:'#000'}}).composite([{input:cell,tile:true,gravity:'northwest'}]).jpeg({quality:94}).toFile('dusk-repeat.jpg')
save('validation.json',audit)
console.log(audit)
