import type {AnimationClip, Bone, BoneTransform, Project, Template, VisualAsset} from '@/domain/types';
import {mountedActionsFor,mountedAssets,mountedClips,mountedEntity,mountedRegistration,mountedResponse,mountedTemplate} from './chibiMounted';
import {tokenItems,tokenRegion,tokenTemplate,TOKEN_MODULES} from './chibiTokenPack';
import {CHIBI_HORSES} from './chibiHorses';

const N:BoneTransform={tx:0,ty:0,rotation:0,scaleX:1,scaleY:1};
const DEFAULT_HORSE='horse_common_bay_tack';
const LOCOMOTION=new Set(['idle','walk','trot','run','charge','stop','jump','rear','hurt','kneel']);
export const supportsMountedCompanion=(beast:string)=>CHIBI_HORSES.animations.some(m=>m.beast===beast&&m.action==='run'&&m.registration?.every(r=>!!r.saddle&&!!r.bit));
export const companionActions=(beast=DEFAULT_HORSE)=>mountedActionsFor(beast).filter(a=>LOCOMOTION.has(a.id));
export const companionTemplateId=(beast=DEFAULT_HORSE)=>mountedTemplate(1,beast).id+'__companion';
const bone=(id:string,parentId:string,tx=0,ty=0):Bone=>({id,name:id,parentId,length:0,restPose:{...N,tx,ty}});

/** Separate editable token parts. All passenger art stays behind the lead rider. */
export function companionTemplate(beast=DEFAULT_HORSE):Template{
 const t=mountedTemplate(1,beast);
 t.id=companionTemplateId(beast);t.name='Вдвоём верхом · тесная посадка';
 t.description='Напарник вплотную за героем, ладони на поясе. Корпус и голова следуют движению седла отдельно.';
 t.bones.push(bone('passenger_root','root',-24,6),bone('passenger_chest','passenger_root',0,-42),
  bone('passenger_head','passenger_chest',-9,-42),bone('passenger_hold_far','root',-42,-30),bone('passenger_hold_near','root',-9,-25));
 for(const b of tokenTemplate(1).boneParts!){
  t.boneParts!.push({...structuredClone(b),id:'passenger_'+b.id,boneId:'passenger_'+b.boneId,zOffset:b.id==='token_body'?-928:-924});
 }
 for(const [module,z] of [['clothes_0',-926],['face_2',-920],['hair_1',-916],['face_10',-918]] as const){
  const m=TOKEN_MODULES.find(m=>m.id===module)!;
  t.boneParts!.push({id:'passenger_'+module,boneId:'passenger_'+m.bone,content:tokenRegion(m.atlas,m.index,m.width,m.height,m.mirror),
   naturalWidth:m.width,naturalHeight:m.height,localX:m.x,localY:m.y,zOffset:z});
 }
 for(const [role,z] of [['far',-854],['near',-614]] as const)t.boneParts!.push({
  id:'passenger_palm_'+role,boneId:'passenger_hold_'+role,content:{kind:'raster',assetId:'mounted_hand_leather'},
  naturalWidth:29,naturalHeight:29,localX:0,localY:0,zOffset:z});
 return t;
}
export function companionClips(beast=DEFAULT_HORSE):AnimationClip[]{
 return mountedClips(1,beast).filter(c=>companionActions(beast).some(a=>c.id.endsWith('__mounted_'+a.id))).map(c=>{
  const action=companionActions(beast).find(a=>c.id.endsWith('__mounted_'+a.id))!;
  c.id=companionTemplateId(beast)+'__'+action.id;c.templateId=companionTemplateId(beast);c.label='Вдвоём верхом · '+action.label.replace('Верхом · ','');
  const times=c.layers[0].tracks.find(t=>t.boneId==='root')!.keyframes.map(k=>k.timeMs);
  const duration=mountedRegistration(action,0,beast).duration;
  const pose=(time:number)=>{
   const r=mountedRegistration(action,time,beast),p=mountedResponse(action,time,beast);
   const f=time/duration,amp=['run','charge','trot'].includes(action.id)?.8:action.id==='walk'?.35:0;
   const sway=amp*Math.sin(f*Math.PI*2-.45);
   return {r,p,sway};
  };
  c.layers[0].tracks.push({boneId:'passenger_root',keyframes:times.map(timeMs=>{
   const {sway}=pose(timeMs);
   return {timeMs,easing:'linear' as const,transform:{...N,rotation:sway}};
  })},{boneId:'passenger_head',keyframes:times.map(timeMs=>{
   const {p,sway}=pose(timeMs);
   return {timeMs,easing:'linear' as const,transform:{...N,rotation:p.head-sway*.6}};
  })},{boneId:'passenger_hold_far',keyframes:times.map(timeMs=>({timeMs,easing:'linear' as const,transform:{...N,rotation:-33}}))},
  {boneId:'passenger_hold_near',keyframes:times.map(timeMs=>({timeMs,easing:'linear' as const,transform:{...N,rotation:-67}}))});
  return c;
 });
}
export function companionEntity(action='run',view:'right'|'left'='right',beast=DEFAULT_HORSE){
 const e=mountedEntity(action,1,view,beast);
 e.id=companionTemplateId(beast)+'__'+action+'__'+view;e.templateId=companionTemplateId(beast);
 e.activeAnimationClipId=companionTemplateId(beast)+'__'+action;e.name='Вдвоём верхом · '+action;
 return e;
}
export function addMountedCompanion(p:Project,assets:Record<string,VisualAsset>,beast=DEFAULT_HORSE){
 p.assets??={};for(const [id,a] of Object.entries(assets))p.assets[id]??=a;
 const t=companionTemplate(beast);
 if(!p.templates.some(x=>x.id===t.id))p.templates.push(t);
 for(const c of companionClips(beast))if(!p.animationClips.some(x=>x.id===c.id))p.animationClips.push(c);
 for(const a of companionActions(beast)){const e=companionEntity(a.id,'right',beast);if(!p.entities.some(x=>x.id===e.id))p.entities.push(e);}
 for(const i of tokenItems())if(!p.items.some(x=>x.id===i.id))p.items.push(i);
}
export async function loadMountedCompanion(beast=DEFAULT_HORSE){
 if(!supportsMountedCompanion(beast))throw Error('Для этого животного нет покадровой посадки всадников. Выберите взрослого коня.');
 const assets=mountedAssets(beast),list=Object.values(assets);
 for(let offset=0;offset<list.length;offset+=8)await Promise.all(list.slice(offset,offset+8).map(async a=>{
  const r=await fetch(a.dataUri);if(!r.ok)throw Error('Не удалось загрузить '+a.name);
  const bytes=new Uint8Array(await r.arrayBuffer());let binary='';
  for(let i=0;i<bytes.length;i+=8192)binary+=String.fromCharCode(...bytes.subarray(i,i+8192));
  a.dataUri='data:image/png;base64,'+btoa(binary);
 }));
 return (project:Project)=>addMountedCompanion(project,assets,beast);
}
