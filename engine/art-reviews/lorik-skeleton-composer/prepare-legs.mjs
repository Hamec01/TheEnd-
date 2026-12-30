import fs from 'node:fs';
import {createRequire} from 'node:module';
import {fileURLToPath} from 'node:url';
import path from 'node:path';
process.chdir(path.dirname(fileURLToPath(import.meta.url)));
const sharp=createRequire(process.env.TEMP+'/telfaren13/package.json')('sharp');
const roots=['../../assets/lorik-skeleton-v1/','D:/asset-composer/artifacts/asset-composer/public/asset-packs/lorik-skeleton-v1/'];
const src=await sharp('leg-parts-source.png').ensureAlpha().raw().toBuffer({resolveWithObject:true}),W=src.info.width,H=src.info.height;
const parts=JSON.parse(fs.readFileSync(roots[0]+'parts.json'));
for(const [i,key] of ['thigh','shin','foot'].entries()){
 const x0=i*W/3,x1=(i+1)*W/3;
 let l=x1,t=H,r=x0,b=0;
 for(let y=0;y<H;y++)for(let x=x0;x<x1;x++)if(src.data[4*(y*W+x)+3]>180){l=Math.min(l,x);r=Math.max(r,x);t=Math.min(t,y);b=Math.max(b,y);}
 let image=await sharp('leg-parts-source.png').extract({left:l,top:t,width:r-l+1,height:b-t+1}).ensureAlpha().raw().toBuffer({resolveWithObject:true});
 for(let j=3;j<image.data.length;j+=4)if(image.data[j]<140)image.data.fill(0,j-3,j+1);
 const z=await sharp(image.data,{raw:{width:image.info.width,height:image.info.height,channels:4}}).resize({height:192}).extend({top:4,bottom:4,left:4,right:4,background:'#00000000'}).png().toBuffer({resolveWithObject:true});
 const w=z.info.width,h=z.info.height;
 parts.parts[key]={file:key+'.png',width:w,height:h,pivot:key==='foot'?[w*.27,h*.12]:[w*.5,7],metres:key==='foot'?.2:.17*w/(h-12)};
 for(const root of roots)fs.writeFileSync(root+key+'.png',z.data);
}
for(const root of roots)fs.writeFileSync(root+'parts.json',JSON.stringify(parts,null,2)+'\n');
console.log(['thigh','shin','foot'].map(k=>parts.parts[k]));
