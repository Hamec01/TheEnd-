import manifest from '../../public/asset-packs/chibi-wolves-v1/manifest.json';
import type {AnimationClip,Entity,Project,Template,VisualAsset,VisualContent} from '@/domain/types';
import {tokenEntity,tokenTemplate} from './chibiTokenPack';

export const CHIBI_WOLVES=manifest;
export const WOLF_COLORS=['grey','black','white'] as const;
export type WolfColor=typeof WOLF_COLORS[number];
export const WOLF_ACTIONS=['idle','walk','run','sleep','attack','guard','howl','death','hurt','eat'].filter(a=>manifest.actions.includes(a));
export const WOLF_COLOR_LABELS:Record<WolfColor,string>={grey:'Серый волк',black:'Чёрный волк',white:'Белый волк'};
export const WOLF_ACTION_LABELS:Record<string,string>={idle:'Стояние',walk:'Шаг',run:'Бег',sleep:'Сон',attack:'Атака',guard:'Защита',howl:'Вой',death:'Смерть',hurt:'Больно',eat:'Ест'};
const PATH=`${import.meta.env.BASE_URL}asset-packs/chibi-wolves-v1/`;
export const wolfFrameId=(color:string,action:string,i:number)=>`wolf_${color}_${action}_${i}`;
export function wolfPreviewAssets():Record<string,VisualAsset>{
 return Object.fromEntries(manifest.animations.flatMap(a=>Array.from({length:a.frames},(_,i)=>{
  const id=wolfFrameId(a.color,a.action,i);return [id,{id,name:a.id+' · '+(i+1),mimeType:'image/png',width:a.frameWidth,height:a.frameHeight,dataUri:PATH+'frames/'+a.id+'-right-'+i+'.png'}];
 })));
}
const frame=(color:string,action:string,i:number):VisualContent=>({kind:'raster',assetId:wolfFrameId(color,action,i)});
export function wolfTemplate(color:WolfColor):Template{
 const base=tokenTemplate(),unit=100/manifest.pixelsPerMetre,[width,height]=manifest.frameSize;
 return {...base,id:'chibi_wolf_'+color,name:WOLF_COLOR_LABELS[color],description:'Рисованный чиби-волк: четыре лапы, десять покадровых анимаций, только RIGHT/LEFT.',skeletonFamily:'custom_2d_v1',rigFamilyId:undefined,viewProfile:'side_view',defaultFacing:'east',views:{east:{key:'east',viewProfile:'side_view'},west:{key:'west',viewProfile:'side_view',mirrorOf:'east'}},entityTypes:['animal'],slots:[],anchors:{},baseBodyLayers:[],
  bones:[{id:'root',name:'Опора лап',parentId:null,length:0,restPose:{tx:0,ty:0,rotation:0,scaleX:1,scaleY:1}}],
  boneParts:[{id:'wolf',boneId:'root',content:frame(color,'guard',0),naturalWidth:width*unit,naturalHeight:height*unit,localX:(width/2-manifest.pivot[0])*unit,localY:(height/2-manifest.pivot[1])*unit,zOffset:0,attachmentFrameMode:'preserve',attachments:Object.fromEntries(manifest.animations.filter(a=>a.color===color).flatMap(a=>Array.from({length:a.frames},(_,i)=>[a.action+'_'+i,frame(color,a.action,i)])))}],previewWidth:Math.ceil(width*unit),previewHeight:Math.ceil(height*unit),thumbnailSvg:`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 384"><image href="${PATH}frames/wolf_${color}_guard-right-0.png" width="512" height="384"/></svg>`};
}
export function wolfClips(color:WolfColor):AnimationClip[]{
 return manifest.animations.filter(a=>a.color===color).map(a=>({id:'chibi_wolf_'+color+'__'+a.action,templateId:'chibi_wolf_'+color,name:'wolf_'+a.action,label:WOLF_ACTION_LABELS[a.action],skeletonFamily:'custom_2d_v1',durationMs:a.durationMs,fps:a.fps,loops:a.loop,
 layers:[{mask:'full_body',tracks:[{boneId:'root',keyframes:[0,a.durationMs].map(timeMs=>({timeMs,easing:'linear',transform:{tx:0,ty:0,rotation:0,scaleX:1,scaleY:1}}))}]}],
 attachments:[{boneId:'root',keyframes:Array.from({length:a.frames},(_,i)=>({timeMs:i*1000/a.fps,name:a.action+'_'+i}))}],reviewMarkers:Array.from({length:a.frames},(_,i)=>({timeMs:i*1000/a.fps,label:WOLF_ACTION_LABELS[a.action]+' · '+(i+1)}))}));
}
export function wolfEntity(color:WolfColor,action='run',view:'right'|'left'='right'):Entity{
 const entity=tokenEntity(WOLF_COLOR_LABELS[color]+' · '+WOLF_ACTION_LABELS[action],0,{});
 return {...entity,id:'chibi_wolf_'+color+'__'+action+'__'+view,templateId:'chibi_wolf_'+color,entityType:'animal',species:'Волки чиби · '+color,slots:[],activeAnimationClipId:'chibi_wolf_'+color+'__'+action,appearance:{...entity.appearance!,view,projection:'authored'}};
}
/** Add-only registration: repeated import leaves authored wolves and their fitting intact. */
export function addChibiWolves(project:Project,assets:Record<string,VisualAsset>){
 project.assets??={};for(const [id,a] of Object.entries(assets))project.assets[id]??=a;
 for(const color of WOLF_COLORS){
  const template=wolfTemplate(color),old=project.templates.find(t=>t.id===template.id);
  if(!old)project.templates.push(template);
  else {const before=old.boneParts?.find(p=>p.id==='wolf'),fresh=template.boneParts![0];if(before)before.attachments={...fresh.attachments,...before.attachments};}
  for(const clip of wolfClips(color))if(!project.animationClips.some(c=>c.id===clip.id))project.animationClips.push(clip);
  for(const action of WOLF_ACTIONS.filter(action=>manifest.animations.some(a=>a.color===color&&a.action===action))){const entity=wolfEntity(color,action);if(!project.entities.some(e=>e.id===entity.id))project.entities.push(entity);}
 }
}
export async function loadChibiWolves(){
 const assets=wolfPreviewAssets(),list=Object.values(assets);
 for(let offset=0;offset<list.length;offset+=8)await Promise.all(list.slice(offset,offset+8).map(async a=>{
  const response=await fetch(a.dataUri);if(!response.ok)throw new Error('Не удалось загрузить волка: '+a.name);
  const blob=await response.blob();a.dataUri=await new Promise<string>((resolve,reject)=>{const reader=new FileReader();reader.onload=()=>resolve(String(reader.result));reader.onerror=()=>reject(new Error('Не удалось прочитать кадр волка'));reader.readAsDataURL(blob);});
 }));
 return (project:Project)=>addChibiWolves(project,assets);
}
