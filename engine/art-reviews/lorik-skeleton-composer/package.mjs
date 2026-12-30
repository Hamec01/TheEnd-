import fs from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {createRequire} from 'node:module';
import {spawnSync} from 'node:child_process';
import {createHash} from 'node:crypto';
process.chdir(path.dirname(fileURLToPath(import.meta.url)));
const sharp=createRequire(process.env.TEMP+'/telfaren13/package.json')('sharp');
const m=JSON.parse(fs.readFileSync('manifest.json','utf8')),dest='../../assets/lorik-skeleton-v1/',mirror='D:/asset-composer/artifacts/asset-composer/public/asset-packs/lorik-skeleton-v1/';
const parts=JSON.parse(fs.readFileSync(dest+'parts.json'));
const selected=process.argv.slice(2),previous=fs.existsSync(dest+'manifest.json')?JSON.parse(fs.readFileSync(dest+'manifest.json')).animations:[];
fs.mkdirSync('preview',{recursive:true});fs.mkdirSync('delivery',{recursive:true});
for(const a of m.animations){
 if(selected.length&&!selected.includes(a.id)){a.files=previous.find(v=>v.id===a.id)?.files;continue;}
 const atlas=await sharp('sheets/'+a.id+'.png').ensureAlpha().raw().toBuffer({resolveWithObject:true});
 a.files={};
 for(const [row,facing] of ['right','left'].entries()){
  const raw={width:atlas.info.width,height:atlas.info.height,channels:4},file=a.id+'-'+facing+'.png';
  await sharp(atlas.data,{raw}).extract({left:0,top:row*384,width:atlas.info.width,height:384}).png().toFile('delivery/'+file);
  const dir='frames/'+a.id+'/'+facing;fs.mkdirSync(dir,{recursive:true});
  for(let i=0;i<a.frames;i++)await sharp(atlas.data,{raw}).extract({left:i*a.frameWidth,top:row*384,width:a.frameWidth,height:384}).png().toFile(dir+'/'+String(i).padStart(3,'0')+'.png');
  const ff=spawnSync('ffmpeg',['-hide_banner','-loglevel','error','-y','-threads','2','-framerate',String(a.fps),'-i',dir+'/%03d.png','-c:v','libwebp_anim','-quality','85','-loop','0','preview/'+a.id+'-'+facing+'.webp'],{encoding:'utf8'});
  if(ff.status)throw Error(ff.stderr);
  a.files[facing]={file,sha256:createHash('sha256').update(fs.readFileSync('delivery/'+file)).digest('hex')};
  if(!a.previewOnly)for(const d of [dest,mirror])fs.copyFileSync('delivery/'+file,d+file);
 }
 const indices=Array.from({length:6},(_,i)=>Math.min(a.frames-1,Math.floor(i*(a.frames-1)/5)));
 const contact=[];
 for(const [row,facing] of ['right','left'].entries())for(const [col,i] of indices.entries()){
  const input=await sharp('frames/'+a.id+'/'+facing+'/'+String(i).padStart(3,'0')+'.png').resize(256,192,{fit:'contain',background:'#344037'}).png().toBuffer();
  contact.push({input,top:row*192,left:col*256});
 }
 await sharp({create:{width:1536,height:384,channels:3,background:'#344037'}}).composite(contact).jpeg({quality:92}).toFile('preview/'+a.id+'-sheet.jpg');
 console.log(a.id);
}
const runtime=m.animations.filter(a=>!a.previewOnly);
const pack={...parts,...m,parts:parts.parts,entryAction:'skeleton_mourn',directions:['right','left'],animations:runtime,deathStages:[
 {defeat:1,collapse:'skeleton_scatter',rise:'skeleton_gather_one_arm',detachedArms:['left'],spawnFrame:6,torsoAttack:'skeleton_attack_one_arm'},
 {defeat:2,collapse:'skeleton_scatter_one_arm',rise:'skeleton_gather_no_arms',detachedArms:['left','right'],spawnFrame:6,torsoAttack:'skeleton_attack_kick_no_arms',movement:'skeleton_flee'},
 {defeat:3,movement:'skeleton_crawl',final:'skeleton_last',revive:false,stopHandsOnFinalDeath:true}
 ],armActors:{left:{idle:'skeleton_arm_l_hover',attack:'skeleton_arm_l_swoop',hit:'skeleton_arm_l_fall'},right:{idle:'skeleton_arm_r_hover',attack:'skeleton_arm_r_swoop',hit:'skeleton_arm_r_fall'}},sourceProject:'engine/art-reviews/lorik-skeleton-composer/asset-composer-project.json'};
for(const d of ['delivery/',dest,mirror])fs.writeFileSync(d+'manifest.json',JSON.stringify(pack,null,2)+'\n');
const cards=m.animations.map(a=>'<article><h2>'+a.label+'</h2><div class="pair"><img src="preview/'+a.id+'-right.webp" alt="Вправо"><img src="preview/'+a.id+'-left.webp" alt="Влево"></div><a href="preview/'+a.id+'-sheet.jpg">Контрольные фазы</a></article>').join('');
fs.writeFileSync('index.html','<!doctype html><html lang="ru"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>Квест Лорика · скелет Милесаны</title><style>body{background:#161c19;color:#e5dfd1;font:16px system-ui;max-width:1100px;margin:30px auto;padding:16px}.pair{display:flex}.pair img{width:50%;background:#344037}article{border-top:1px solid #525b50;padding-top:12px}a{color:#d8b27f}h2{font-size:20px}</style><h1>Скелет Милесаны · квест Лорика</h1><p>При входе игрока сидит у мага и будто плачет. Два воскрешения. После первого отдельно атакует одна рука, после второго обе, а туловище может пинаться. Третья смерть окончательная.</p><p><a href="asset-composer-project.json" download>Проект Asset Composer</a> · <a href="README.ru.md">Отчёт</a></p>'+cards+'</html>');
fs.writeFileSync('delivery-validation.json',JSON.stringify({nativeProjectSha256:createHash('sha256').update(fs.readFileSync('asset-composer-project.json')).digest('hex'),clips:m.animations.length,gameAnimations:runtime.length,transparentStrips:runtime.length*2,animatedPreviews:m.animations.length*2,initialAction:'skeleton_mourn',resurrections:2,gameIntegration:false,anatomicalXray:'Unsupported custom token. Shared generator attempted. Native transforms and draw order recorded; no anatomy substituted.'},null,2)+'\n');
