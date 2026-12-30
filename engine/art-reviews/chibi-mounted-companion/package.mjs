import fs from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {createRequire} from 'node:module';
import {spawnSync} from 'node:child_process';
process.chdir(path.dirname(fileURLToPath(import.meta.url)));
const sharp=createRequire(process.env.TEMP+'/telfaren13/package.json')('sharp');
const manifest=JSON.parse(fs.readFileSync('manifest.json','utf8'));
fs.mkdirSync('preview',{recursive:true});
for(const a of manifest.actions){
 const atlas=fs.existsSync('sheets/'+a.id+'.png')?await sharp('sheets/'+a.id+'.png').ensureAlpha().raw().toBuffer({resolveWithObject:true}):null;
 for(const [row,facing] of ['right','left'].entries()){
  if(atlas){
   const dir='frames/'+a.id+'/'+facing;
   fs.mkdirSync(dir,{recursive:true});
   for(let i=0;i<a.frames;i++)await sharp(atlas.data,{raw:{width:atlas.info.width,height:atlas.info.height,channels:4}}).extract({left:i*640,top:row*640,width:640,height:640}).png().toFile(dir+'/'+String(i).padStart(3,'0')+'.png');
  }
  const files=fs.readdirSync('frames/'+a.id+'/'+facing).filter(f=>f.endsWith('.png')).sort();
  if(files.length!==a.frames)throw Error(a.id+' missing frames');
  const ff=spawnSync('ffmpeg',['-hide_banner','-loglevel','error','-y','-framerate',String(a.previewFps),'-i','frames/'+a.id+'/'+facing+'/%03d.png','-c:v','libwebp_anim','-quality','85','-loop','0','preview/'+a.id+'-'+facing+'.webp'],{encoding:'utf8'});
  if(ff.status)throw Error(ff.stderr);
 }
}
for(const action of ['idle','run','jump','stop','rear']){
 const a=manifest.actions.find(a=>a.id===action);
 const parts=[];
 for(const [j,facing] of ['right','left'].entries())for(let i=0;i<4;i++){
  const frame=Math.min(a.frames-1,Math.floor(i*(a.frames-1)/3));
  const input=await sharp('frames/'+action+'/'+facing+'/'+String(frame).padStart(3,'0')+'.png').resize(320).png().toBuffer();
  parts.push({input,top:j*320,left:i*320});
 }
 await sharp({create:{width:1280,height:640,channels:3,background:'#344037'}}).composite(parts).jpeg({quality:93}).toFile('preview/'+action+'-sheet.jpg');
}
await sharp('frames/idle/right/000.png').flatten({background:'#344037'}).jpeg({quality:95}).toFile('preview/pose.jpg');
const cards=manifest.actions.map(a=>'<article><h2>'+a.label+'</h2><div class="pair"><img src="preview/'+a.id+'-right.webp" alt="Вправо"><img src="preview/'+a.id+'-left.webp" alt="Влево"></div></article>').join('');
fs.writeFileSync('index.html','<!doctype html><html lang="ru"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>Напарник за героем</title><style>body{background:#151c19;color:#e5dfd1;font:16px system-ui;max-width:1100px;margin:32px auto;padding:16px}article{border-top:1px solid #525b50;padding-top:12px}.pair{display:flex}.pair img{width:50%;background:#344037}a{color:#d8b27f}h2{font-size:20px}</style><h1>Напарник вплотную за героем</h1><p>Девять движений гнедого коня в обе стороны. Напарник собран из готовых рисованных частей чиби. Корпус следует посадке, голова слегка покачивается, ладони закреплены у пояса героя.</p><p><a href="asset-composer-project.json" download>Проект Asset Composer</a> · <a href="README.ru.md">Описание и ограничения</a></p>'+cards+'</html>');
console.log(manifest.actions.length+' actions, '+manifest.actions.length*2+' animated previews');
