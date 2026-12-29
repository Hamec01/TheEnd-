// Collect the real native RIGHT/LEFT exports; no alternative animal renderer.
import fs from 'node:fs';
import path from 'node:path';
import {createRequire} from 'node:module';
const composer=process.env.THEEND_ASSET_COMPOSER_ROOT||'D:/asset-composer/artifacts/asset-composer';
const require=createRequire(path.resolve(composer,'package.json'));
const {Resvg}=require('@resvg/resvg-js');
const root=path.resolve('engine/art-reviews/farm-final-20261229');
const src=path.join(root,'native'),out=path.join(root,'contacts');fs.mkdirSync(out,{recursive:true});
const order=['idle','walk','run','eat','sleep','hurt','death','guard','attack','voice'];
const files=[];
for(const id of ['cow_brown','goose_white','bull_black','ram_white']){
 const actions=order.filter(a=>fs.existsSync(path.join(src,`${id}-${a}-right-review.png`)));
 for(let start=0;start<actions.length;start+=2){
  const pair=actions.slice(start,start+2);let body='';
  for(let row=0;row<pair.length;row++)for(let col=0;col<2;col++){
   const file=path.join(src,`${id}-${pair[row]}-${col?'left':'right'}-review.png`);
   const uri='data:image/png;base64,'+fs.readFileSync(file).toString('base64');
   body+=`<image href="${uri}" x="${col*1024}" y="${row*512}" width="1024" height="512"/>`;
  }
  const name=`${id}-${start/2+1}.png`;
  fs.writeFileSync(path.join(out,name),new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="2048" height="${pair.length*512}">${body}</svg>`).render().asPng());
  files.push({file:name,species:id,actions:pair,profiles:['right','left'],source:'native Composer exports'});
 }
}
fs.writeFileSync(path.join(out,'index.json'),JSON.stringify(files,null,2));
console.log(`Collected ${files.length} contact sheets from the native RIGHT/LEFT review files`);
