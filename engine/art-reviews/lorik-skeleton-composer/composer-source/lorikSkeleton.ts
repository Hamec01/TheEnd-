import raw from '../../public/asset-packs/lorik-skeleton-v1/parts.json';
import type {AnimationClip,Bone,BonePart,BoneTransform,Project,Template,VisualAsset} from '@/domain/types';
import {tokenEntity,tokenTemplate} from './chibiTokenPack';

const PATH=import.meta.env.BASE_URL+'asset-packs/lorik-skeleton-v1/';
const N:BoneTransform={tx:0,ty:0,rotation:0,scaleX:1,scaleY:1};
type P=Partial<BoneTransform>;
type Part={file:string;width:number;height:number;pivot:number[];metres:number};
const PARTS=raw.parts as Record<string,Part>;
export const LORIK_ACTIONS=[
 ['skeleton_mourn','Начало квеста · сидит и будто плачет',16,12,true],
 ['skeleton_sit_guard','Охраняет тело мага',12,8,true],
 ['skeleton_notice','Замечает героя и встаёт',10,10,false],
 ['skeleton_idle','Боевой покой',12,12,true],
 ['skeleton_walk','Движение к герою',12,12,true],
 ['skeleton_attack','Удар костяным кулаком',12,12,false],
 ['skeleton_attack_arm_club','Отрывает руку, бьёт ею и крепит обратно',18,12,false],
 ['skeleton_attack_overhead','Двумя руками сверху вниз',12,12,false],
 ['skeleton_attack_scratch','Быстро царапает',8,16,false],
 ['skeleton_attack_haymaker','Размашистые неумелые удары',16,12,false],
 ['skeleton_attack_kick','Удар костяной ногой',12,12,false],
 ['skeleton_attack_kick_no_arms','Без рук · удар ногой',12,12,false],
 ['skeleton_run','Бег',10,12,true],
 ['skeleton_dodge_back','Отпрыгивает от удара',12,12,false],
 ['skeleton_guard','Закрывается руками',10,12,false],
 ['skeleton_hurt','Получает удар',8,12,false],
 ['skeleton_scatter','Первый разлёт · отрывается левая рука',12,12,false],
 ['skeleton_gather_one_arm','Поднимается с одной рукой',14,12,false],
 ['skeleton_attack_one_arm','Удар оставшейся рукой',12,12,false],
 ['skeleton_scatter_one_arm','Второй разлёт · отрывается правая рука',12,12,false],
 ['skeleton_gather_no_arms','Поднимается без рук',14,12,false],
 ['skeleton_gather','Собирается с двумя руками · сброс боя',14,12,false],
 ['skeleton_flee','Убегает без рук и оглядывается',10,12,true],
 ['skeleton_crawl','Ползёт к магу без рук',12,10,true],
 ['skeleton_last','Последнее движение у тела мага',14,8,false],
 ['skeleton_arm_l_hover','Левая рука · зависание',12,12,true],
 ['skeleton_arm_l_swoop','Левая рука · замах, удар и возврат',8,14,false],
 ['skeleton_arm_l_fall','Левая рука · сбита на землю',10,12,false],
 ['skeleton_arm_r_hover','Правая рука · зависание',12,12,true],
 ['skeleton_arm_r_swoop','Правая рука · замах, удар и возврат',8,14,false],
 ['skeleton_arm_r_fall','Правая рука · сбита на землю',10,12,false],
 ['skeleton_quest_phases','Квест · две руки отделяются по очереди',168,12,false],
] as const;
export type LorikAction=typeof LORIK_ACTIONS[number];
export const lorikTemplateId='lorik_skeleton_composer_v1';
export const lorikClipId=(id:string)=>lorikTemplateId+'__'+id;
const bone=(id:string,parentId:string|null,tx=0,ty=0):Bone=>({id,name:id,parentId,length:0,restPose:{...N,tx,ty}});
function part(id:string,boneId:string,key:string,zOffset:number):BonePart{
 const a=PARTS[key],unit=a.metres*100/a.width;
 return {id,boneId,content:{kind:'raster',assetId:'lorik_'+key},naturalWidth:a.width*unit,naturalHeight:a.height*unit,localX:(a.width/2-a.pivot[0])*unit,localY:(a.height/2-a.pivot[1])*unit,zOffset,attachmentFrameMode:'preserve'};
}
export function lorikTemplate():Template{
 const t=tokenTemplate(1);
 Object.assign(t,{id:lorikTemplateId,name:'Милесана · скелет и две самостоятельные руки',description:'Нативная сборка из готовых частей. Два разлёта, две отдельные атакующие руки, побег без рук и последний путь к магу.',slots:[],previewWidth:512,previewHeight:384,bones:[bone('root',null),bone('chest','root'),bone('head','root',2,-80),bone('arm_l','root',-10,-66),bone('arm_r','root',20,-66),...['l','r'].flatMap(s=>[bone('thigh_'+s,'root',s==='l'?-8:15,-42),bone('shin_'+s,'thigh_'+s,0,17),bone('foot_'+s,'shin_'+s,0,15)]),...Array.from({length:5},(_,i)=>bone('loose_'+(i+1),'root')),bone('beloved','root',130,0)]});
 const skull=part('lorik_skull','head','skull',-790);
 skull.attachments=Object.fromEntries(['skull','skull_angry','skull_sad','skull_pain'].map(k=>[k,{kind:'raster' as const,assetId:'lorik_'+k}]));
 t.boneParts=[part('lorik_far_arm','arm_r','arm',-910),part('lorik_ribs','chest','ribs',-900),skull,part('lorik_near_arm','arm_l','arm',-600),...Array.from({length:5},(_,i)=>part('lorik_loose_'+(i+1),'loose_'+(i+1),'bone_'+(i+1),-920+i)),part('lorik_beloved','beloved','mage_body',-940)];
 for(const p of t.boneParts.filter(p=>p.boneId.startsWith('arm_')))p.attachments={open:{kind:'raster',assetId:'lorik_arm'},fist:{kind:'raster',assetId:'lorik_arm_fist'}};
 for(const [side,z] of [['r',-935],['l',-615]] as const)for(const [i,key] of ['thigh','shin','foot'].entries())t.boneParts.push(part('lorik_'+key+'_'+side,key+'_'+side,key,z+i));
 const rest=lorikPose('skeleton_idle',0).transforms;
 for(const b of t.bones)if(rest[b.id])Object.assign(b.restPose,{tx:rest[b.id].tx,ty:rest[b.id].ty,rotation:rest[b.id].rotation});
 return t;
}
const ease=(t:number)=>{t=Math.max(0,Math.min(1,t));return t*t*(3-2*t);};
const lerp=(a:number,b:number,t:number)=>a+(b-a)*t;
function keyed(t:number,values:number[]){
 const f=Math.max(0,Math.min(1,t))*(values.length-1),i=Math.min(values.length-2,Math.floor(f));
 return lerp(values[i],values[i+1],ease(f-i));
}
type Pose={transforms:Record<string,BoneTransform>;head:string;left:string;right:string};
export function lorikPose(id:string,f:number):Pose{
 const q:Pose={transforms:{root:{...N},chest:{...N},head:{...N,tx:2,ty:-80},arm_l:{...N,tx:-10,ty:-66,rotation:78},arm_r:{...N,tx:20,ty:-66,rotation:95},beloved:{...N,scaleX:0,scaleY:0}},head:'skull_angry',left:'open',right:'open'};
 const p=(b:string,v:P)=>Object.assign(q.transforms[b]??=( {...N}),v);
 const hide=(b:string)=>p(b,{scaleX:0,scaleY:0});
 const wave=Math.sin(f*Math.PI*2);
 for(let i=1;i<=5;i++)hide('loose_'+i);
 for(const side of ['l','r']){
  p('thigh_'+side,{tx:side==='l'?-8:15,ty:-42});
  p('shin_'+side,{ty:17});p('foot_'+side,{ty:15});
 }
 if(id==='skeleton_quest_phases'){
  const phases:[string,number][]=[['skeleton_mourn',1.2],['skeleton_notice',1],['skeleton_attack',1],['skeleton_scatter',1],['skeleton_gather_one_arm',1.2],['skeleton_attack_one_arm',1],['skeleton_scatter_one_arm',1],['skeleton_gather_no_arms',1.2],['skeleton_attack_kick_no_arms',1.4],['skeleton_crawl',1.4],['skeleton_last',2.6]];
  let time=f*14,index=0,start=0;while(index<phases.length-1&&time>=start+phases[index][1])start+=phases[index++][1];
  const [action,duration]=phases[index],out=lorikPose(action,Math.min(1,(time-start)/duration));
  out.transforms.beloved={...N,tx:137,ty:0};
  for(const [side,birth] of [['l',3.7],['r',6.9]] as const)if(time>=birth){
   const hit=lorikPose('skeleton_arm_'+side+'_swoop',((time-birth)%(8/14))/(8/14));
   const b='arm_'+side;out.transforms[b]={...hit.transforms[b],tx:hit.transforms[b].tx+(side==='l'?0:25),ty:hit.transforms[b].ty-(side==='r'?27:0)};
   if(side==='l')out.left=hit.left;else out.right=hit.right;
   if(index===10&&f>.95)out.transforms[b].scaleX=out.transforms[b].scaleY=0;
  }
  if(index>=9){const progress=ease((time-11.4)/2.6);out.transforms.chest.tx+=60*progress;out.transforms.head.tx+=60*progress;}
  return out;
 }
 if(id.startsWith('skeleton_arm_')){
  for(const s of ['l','r'])hide('thigh_'+s);
  for(const b of ['chest','head','arm_l','arm_r'])hide(b);
  const side=id.includes('_l_')?'l':'r',b='arm_'+side;
  p(b,{...N,tx:-38,ty:-100,rotation:-12});
  if(id.endsWith('_hover'))p(b,{tx:-36+wave*3,ty:-100+Math.cos(f*Math.PI*2)*4,rotation:-12+wave*4});
  if(id.endsWith('_swoop')){
   p(b,{tx:keyed(f,[-38,-60,-8,55,50,5,-25,-38]),ty:keyed(f,[-100,-112,-103,-94,-96,-108,-108,-100]),rotation:keyed(f,[-12,-28,-7,4,0,-12,-19,-12])});
   q.left=q.right=f>.27&&f<.75?'fist':'open';
  }
  if(id.endsWith('_fall'))p(b,{tx:lerp(-38,-5,ease(f)),ty:lerp(-100,-8,ease(f))-Math.sin(f*Math.PI)*20,rotation:keyed(f,[-12,35,100,170,170])});
  return q;
 }
 const noArms=['skeleton_flee','skeleton_crawl','skeleton_last','skeleton_gather_no_arms','skeleton_attack_kick_no_arms'].includes(id);
 const oneArm=id.endsWith('_one_arm');
 if(noArms||oneArm)hide('arm_l');
 if(noArms)hide('arm_r');
 if(id==='skeleton_mourn'){
  const sob=Math.pow(Math.max(0,Math.sin(f*Math.PI*4)),3)*2.1;
  q.head='skull_sad';p('chest',{ty:7-sob,rotation:18+sob});p('head',{tx:19,ty:-59-sob,rotation:28+sob*1.7});
  p('arm_l',{tx:4,ty:-60-sob,rotation:-75+sob});p('arm_r',{tx:23,ty:-58-sob,rotation:-115-sob});
  p('root',{ty:6});
  for(const s of ['l','r']){p('thigh_'+s,{ty:-35,rotation:s==='l'?-68:63});p('shin_'+s,{rotation:s==='l'?105:-93});p('foot_'+s,{rotation:s==='l'?-35:31});}
 }else if(id==='skeleton_sit_guard'){
  q.head='skull';p('chest',{ty:7+wave,rotation:12+wave*1.5});p('head',{tx:13+wave*2,ty:-67+wave,rotation:15+wave*2});
  p('arm_l',{tx:-12,ty:-45+wave,rotation:85});p('arm_r',{tx:25,ty:-45+wave,rotation:108});
 }else if(id==='skeleton_notice'){
  const u=ease(f);q.head=f<.42?'skull':'skull_angry';
  p('chest',{ty:7*(1-u),rotation:12*(1-u)});p('head',{tx:lerp(13,2,u),ty:lerp(-67,-80,u),rotation:15*(1-u)});
  p('arm_l',{ty:lerp(-45,-66,u),rotation:lerp(85,50,u)});p('arm_r',{ty:lerp(-45,-66,u),rotation:lerp(108,95,u)});
 }else if(id==='skeleton_idle'||id==='skeleton_walk'||id==='skeleton_run'){
  const stride=id==='skeleton_idle'?0:id==='skeleton_run'?2:1;p('chest',{ty:-Math.abs(wave)*stride*3,rotation:wave*(stride?3:1)});
  p('head',{ty:-80-Math.abs(wave)*stride*3,rotation:wave*2});p('arm_l',{rotation:78-wave*(stride?20:3)});p('arm_r',{rotation:95+wave*(stride?20:3)});
  for(const [s,sign] of [['l',1],['r',-1]] as const){p('thigh_'+s,{rotation:wave*sign*stride*25});p('shin_'+s,{rotation:Math.max(0,-wave*sign)*stride*24});p('foot_'+s,{rotation:-wave*sign*stride*12});}
 }else if(id==='skeleton_attack_arm_club'){
  const grip=keyed(f,[78,0,-110,-150,-80,0,30,78]);
  const held=ease((f-.1)/.08)*(1-ease((f-.82)/.12));
  p('arm_l',{tx:keyed(f,[-10,-44,-10,5,10,12,0,-10]),ty:keyed(f,[-66,-66,-68,-72,-66,-65,-66,-66]),rotation:grip});q.left='fist';
  if(held>0){const angle=grip*Math.PI/180,base=q.transforms.arm_l;p('arm_r',{tx:lerp(20,base.tx+Math.cos(angle)*64,held),ty:lerp(-66,base.ty+Math.sin(angle)*64,held),rotation:lerp(95,grip+keyed(f,[0,0,-45,-45,-20,0,25,0]),held)});q.right='open';}
  p('chest',{rotation:keyed(f,[0,-6,-10,12,8,-2,0])});p('head',{rotation:keyed(f,[0,3,7,-6,-4,0,0])});
 }else if(id==='skeleton_attack_overhead'){
  const turn=keyed(f,[78,-95,-120,-130,20,54,78]);p('arm_l',{rotation:turn});p('arm_r',{rotation:turn-14});q.left=q.right='fist';
  p('chest',{rotation:keyed(f,[0,-9,-15,-9,20,9,0])});p('head',{rotation:keyed(f,[0,6,9,7,-12,-6,0])});
 }else if(id==='skeleton_attack_scratch'){
  p('arm_l',{rotation:keyed(f,[60,-20,-42,10,75,60]),tx:keyed(f,[-10,-20,-4,18,3,-10])});p('chest',{rotation:keyed(f,[0,-4,0,10,4,0])});q.left='open';
 }else if(id==='skeleton_attack_haymaker'){
  p('arm_l',{rotation:keyed(f,[78,-145,-110,35,85,78,78])});p('arm_r',{rotation:keyed(f,[95,95,95,-140,-90,30,95])});q.left=q.right='fist';
  p('chest',{rotation:keyed(f,[0,-12,16,8,-15,14,0]),tx:keyed(f,[0,-6,10,3,-5,9,0])});p('head',{rotation:keyed(f,[0,8,-10,-4,8,-9,0])});
 }else if(id==='skeleton_attack_kick'||id==='skeleton_attack_kick_no_arms'){
  p('thigh_l',{rotation:keyed(f,[0,30,65,-80,-88,-36,0])});p('shin_l',{rotation:keyed(f,[0,75,115,8,-4,18,0])});p('foot_l',{rotation:keyed(f,[0,-30,-70,5,4,0,0])});
  p('chest',{rotation:keyed(f,[0,3,-6,-15,-16,-7,0]),tx:keyed(f,[0,-2,-4,-9,-10,-4,0])});p('head',{rotation:keyed(f,[0,0,4,10,12,6,0])});
 }else if(id==='skeleton_dodge_back'){
  p('root',{tx:keyed(f,[0,-8,-30,-50,-65,-68,-68]),ty:-Math.sin(f*Math.PI)*22});p('chest',{rotation:keyed(f,[0,-10,-19,-16,-8,0,0])});
  p('thigh_l',{rotation:keyed(f,[0,-35,-50,-40,15,0,0])});p('thigh_r',{rotation:keyed(f,[0,38,53,35,-12,0,0])});
 }else if(id==='skeleton_attack'||id==='skeleton_attack_one_arm'){
  const b=oneArm?'arm_r':'arm_l',strike=keyed(f,[78,15,-145,-155,-15,28,78]);
  p(b,{tx:(oneArm?20:-10)+keyed(f,[0,-3,-5,0,20,8,0]),rotation:strike});q.left=q.right=f>.35&&f<.8?'fist':'open';
  p('chest',{rotation:keyed(f,[0,-5,-9,-5,12,4,0])});p('head',{rotation:keyed(f,[0,3,7,3,-8,-2,0])});
 }else if(id==='skeleton_guard'){
  p('arm_l',{tx:2,ty:-75,rotation:keyed(f,[78,-70,-85,-85,78])});p('arm_r',{tx:25,ty:-72,rotation:keyed(f,[95,-100,-105,-105,95])});q.left=q.right='fist';
  p('chest',{rotation:keyed(f,[0,-9,-12,-8,0])});
 }else if(id==='skeleton_hurt'){
  q.head='skull_pain';p('chest',{tx:keyed(f,[0,-5,-9,-3,0]),rotation:keyed(f,[0,-12,-18,-7,0])});p('head',{tx:keyed(f,[2,-2,-7,0,2]),rotation:keyed(f,[0,-16,11,-5,0])});
 }else if(id.includes('scatter')||id.includes('gather')){
  const gather=id.includes('gather'),u=ease(gather?1-f:f),arc=Math.sin(u*Math.PI);
  q.head=u>.4?'skull_sad':'skull_angry';
  p('chest',{tx:-23*u,ty:-5*u-26*arc,rotation:-70*u,scaleX:1,scaleY:1});
  p('head',{tx:2+54*u,ty:-80+66*u-32*arc,rotation:74*u});
  const last=id==='skeleton_scatter_one_arm';
  for(const [b,index] of [['arm_l',0],['arm_r',1]] as const){
   if(noArms||oneArm&&index===0)continue;
   const detach=!gather&&(index===0||last);
   if(detach){p(b,{tx:lerp(index?-10:20,index?64:-65,u),ty:lerp(-66,-103,u)-28*arc,rotation:lerp(78,-12,u)});if(f>=.5)hide(b);}
   else p(b,{tx:(index?20:-10)+(index?46:-58)*u,ty:-66+53*u-22*arc,rotation:78+u*(index?90:-110)});
  }
  for(let i=1;i<=5;i++)p('loose_'+i,{tx:[-64,-30,10,57,80][i-1]*u,ty:-25+18*u-(22+i*3)*arc,rotation:(i%2?-1:1)*u*(45+i*25),scaleX:u>.09?Math.min(1,u*2):0,scaleY:u>.09?Math.min(1,u*2):0});
 }else if(id==='skeleton_flee'){
  q.head=f>.3&&f<.7?'skull_sad':'skull_pain';p('chest',{rotation:17+wave*4,ty:-Math.abs(wave)*6});p('head',{tx:15,ty:-80-Math.abs(wave)*6,rotation:keyed(f,[8,-17,-25,-17,8])});
 }else if(id==='skeleton_crawl'){
  q.head='skull_sad';p('chest',{tx:-15+wave*4,ty:-8-Math.max(0,wave)*4,rotation:75-wave*6});p('head',{tx:39+wave*6,ty:-23-Math.max(0,wave)*3,rotation:23-wave*3});
 }else if(id==='skeleton_last'){
  const u=ease(Math.min(1,f/.8));q.head='skull_sad';p('chest',{tx:lerp(-15,-25,u),ty:-8,rotation:lerp(75,85,u)});p('head',{tx:lerp(39,46,u),ty:lerp(-23,-10,u),rotation:lerp(23,68,u)});
 }
 const collapse=id.includes('scatter')?ease(f):id.includes('gather')?1-ease(f):0;
 const floor=['skeleton_crawl','skeleton_last'].includes(id);
 const lift=floor?0:42*(1-collapse);
 for(const b of ['chest','head','arm_l','arm_r'])q.transforms[b].ty-=lift;
 if(floor||collapse>.12)for(const s of ['l','r'])hide('thigh_'+s);
 return q;
}
export function lorikClips():AnimationClip[]{
 const template=lorikTemplate();
 return LORIK_ACTIONS.map(a=>{
  const [id,label,frames,fps,loop]=a,durationMs=frames/fps*1000;
  const ts=Array.from({length:frames+1},(_,i)=>i/frames),poses=ts.map(f=>lorikPose(id,f));
  const bones=Object.keys(poses[0].transforms);
  const tracks=bones.map(boneId=>({boneId,keyframes:ts.map((f,i)=>{
   const v=poses[i].transforms[boneId]??{...N},rest=template.bones.find(b=>b.id===boneId)!.restPose;
   return {timeMs:f*durationMs,easing:'linear' as const,transform:{...v,tx:v.tx-rest.tx,ty:v.ty-rest.ty,rotation:v.rotation-rest.rotation}};
  })}));
  return {id:lorikClipId(id),templateId:lorikTemplateId,name:id,label:'Милесана · '+label,skeletonFamily:'chibi_token_v1',durationMs,fps:24,loops:loop,layers:[{mask:'full_body',tracks}],
   attachments:['head','arm_l','arm_r'].map(boneId=>({boneId,keyframes:ts.map((f,i)=>({timeMs:f*durationMs,name:boneId==='head'?poses[i].head:boneId==='arm_l'?poses[i].left:poses[i].right}))})),
   reviewMarkers:(id==='skeleton_last'?[0,.2,.4,.6,.8,1]:[0,.18,.36,.5,.7,1]).map((f,i)=>({timeMs:f*durationMs,label:['Начало','Подготовка','Замах / отрыв','Контакт / разлёт','Возврат / падение','Конец'][i]})),
  } as AnimationClip;
 });
}
export function lorikEntity(action='skeleton_mourn',view:'right'|'left'='right'){
 const e=tokenEntity('Милесана · '+LORIK_ACTIONS.find(a=>a[0]===action)![1],1,{});
 e.id=lorikClipId(action)+'__'+view;e.templateId=lorikTemplateId;e.activeAnimationClipId=lorikClipId(action);e.appearance!.view=view;e.entityType='monster';e.slots=[];return e;
}
export function lorikAssets():Record<string,VisualAsset>{
 return Object.fromEntries(Object.entries(PARTS).map(([key,a])=>['lorik_'+key,{id:'lorik_'+key,name:key,mimeType:'image/png',width:a.width,height:a.height,dataUri:PATH+a.file}]));
}
export function addLorikSkeleton(p:Project,assets:Record<string,VisualAsset>){
 p.assets??={};Object.assign(p.assets,assets);
 const t=lorikTemplate();if(!p.templates.some(x=>x.id===t.id))p.templates.push(t);
 for(const c of lorikClips())if(!p.animationClips.some(x=>x.id===c.id))p.animationClips.push(c);
 for(const a of LORIK_ACTIONS){const e=lorikEntity(a[0]);if(!p.entities.some(x=>x.id===e.id))p.entities.push(e);}
}
export async function loadLorikSkeleton(){
 const assets=lorikAssets();
 await Promise.all(Object.values(assets).map(async a=>{const r=await fetch(a.dataUri);if(!r.ok)throw Error('Не загружена часть скелета '+a.name);const bytes=new Uint8Array(await r.arrayBuffer());let binary='';for(let i=0;i<bytes.length;i+=8192)binary+=String.fromCharCode(...bytes.subarray(i,i+8192));a.dataUri='data:image/png;base64,'+btoa(binary);}));
 return (p:Project)=>addLorikSkeleton(p,assets);
}
