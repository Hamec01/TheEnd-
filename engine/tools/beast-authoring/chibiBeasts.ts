import raw from '../../public/asset-packs/chibi-beasts-v1/manifest.json';
import type {AnimationClip,Entity,Project,Template,VisualAsset,VisualContent} from '@/domain/types';
import {tokenEntity,tokenTemplate} from './chibiTokenPack';
import {WOLF_ACTION_LABELS} from './chibiWolves';
interface Species {id:string;name:string;pixelsPerMetre:number;actions:string[];bones:string}
interface Motion {id:string;beast:string;action:string;frames:number;frameWidth:number;frameHeight:number;fps:number;durationMs:number;loop:boolean;pixelsPerMetre:number}
export const CHIBI_BEASTS=raw as unknown as {species:Species[];animations:Motion[]};
export const BEAST_ACTION_LABELS={...WOLF_ACTION_LABELS,alert:'Насторожился'} as Record<string,string>;
const PATH=`${import.meta.env.BASE_URL}asset-packs/chibi-beasts-v1/`;
const frameId=(beast:string,action:string,i:number)=>`${beast}_${action}_${i}`;
const frame=(beast:string,action:string,i:number):VisualContent=>({kind:'raster',assetId:frameId(beast,action,i)});
export function beastPreviewAssets(beast?:string):Record<string,VisualAsset>{
 return Object.fromEntries(CHIBI_BEASTS.animations.filter(a=>!beast||a.beast===beast).flatMap(a=>Array.from({length:a.frames},(_,i)=>{const id=frameId(a.beast,a.action,i);return [id,{id,name:a.id+' · '+(i+1),mimeType:'image/png',width:a.frameWidth,height:a.frameHeight,dataUri:PATH+'frames/'+a.id+'-right-'+i+'.png'}];})));
}
export function beastTemplate(beast:string):Template{
 const species=CHIBI_BEASTS.species.find(s=>s.id===beast);if(!species)throw new Error('Неизвестный зверь: '+beast);
 const unit=100/species.pixelsPerMetre,base=tokenTemplate();
 return {...base,id:'chibi_beast_'+beast,name:species.name,description:'Рисованный дикий зверь: покадровая анимация RIGHT/LEFT, единый масштаб всех действий.',skeletonFamily:'custom_2d_v1',rigFamilyId:undefined,viewProfile:'side_view',defaultFacing:'east',views:{east:{key:'east',viewProfile:'side_view'},west:{key:'west',viewProfile:'side_view',mirrorOf:'east'}},entityTypes:['animal'],slots:[],anchors:{},baseBodyLayers:[],
 bones:[{id:'root',name:'Опора лап',parentId:null,length:0,restPose:{tx:0,ty:0,rotation:0,scaleX:1,scaleY:1}}],
 boneParts:[{id:'animal',boneId:'root',content:frame(beast,'idle',0),naturalWidth:512*unit,naturalHeight:384*unit,localX:0,localY:-144*unit,zOffset:0,attachmentFrameMode:'preserve',attachments:Object.fromEntries(CHIBI_BEASTS.animations.filter(a=>a.beast===beast).flatMap(a=>Array.from({length:a.frames},(_,i)=>[a.action+'_'+i,frame(beast,a.action,i)])))}],previewWidth:Math.ceil(512*unit),previewHeight:Math.ceil(384*unit),thumbnailSvg:`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 384"><image href="${PATH}frames/${beast}_idle-right-0.png" width="512" height="384"/></svg>`};
}
export function beastClips(beast:string):AnimationClip[]{
 return CHIBI_BEASTS.animations.filter(a=>a.beast===beast).map(a=>({id:'chibi_beast_'+beast+'__'+a.action,templateId:'chibi_beast_'+beast,name:'beast_'+a.action,label:BEAST_ACTION_LABELS[a.action],skeletonFamily:'custom_2d_v1',durationMs:a.durationMs,fps:a.fps,loops:a.loop,
 layers:[{mask:'full_body',tracks:[{boneId:'root',keyframes:[0,a.durationMs].map(timeMs=>({timeMs,easing:'linear',transform:{tx:0,ty:0,rotation:0,scaleX:1,scaleY:1}}))}]}],attachments:[{boneId:'root',keyframes:Array.from({length:a.frames},(_,i)=>({timeMs:i*1000/a.fps,name:a.action+'_'+i}))}],reviewMarkers:Array.from({length:a.frames},(_,i)=>({timeMs:i*1000/a.fps,label:BEAST_ACTION_LABELS[a.action]+' · '+(i+1)}))}));
}
export function beastEntity(beast:string,action='idle',view:'right'|'left'='right'):Entity{
 const species=CHIBI_BEASTS.species.find(s=>s.id===beast)!;const e=tokenEntity(species.name+' · '+BEAST_ACTION_LABELS[action],0,{});
 return {...e,id:'chibi_beast_'+beast+'__'+action+'__'+view,templateId:'chibi_beast_'+beast,entityType:'animal',species:species.name,slots:[],activeAnimationClipId:'chibi_beast_'+beast+'__'+action,appearance:{...e.appearance!,view,projection:'authored'}};
}
export function addChibiBeasts(project:Project,assets:Record<string,VisualAsset>,beast?:string){
 project.assets??={};for(const [id,a] of Object.entries(assets))project.assets[id]??=a;
 for(const s of CHIBI_BEASTS.species.filter(s=>!beast||s.id===beast)){
  const t=beastTemplate(s.id),old=project.templates.find(x=>x.id===t.id);
  if(!old)project.templates.push(t);else{const before=old.boneParts?.find(p=>p.id==='animal');if(before)before.attachments={...t.boneParts![0].attachments,...before.attachments};}
  for(const c of beastClips(s.id))if(!project.animationClips.some(x=>x.id===c.id))project.animationClips.push(c);
  for(const a of CHIBI_BEASTS.animations.filter(a=>a.beast===s.id)){const e=beastEntity(s.id,a.action);if(!project.entities.some(x=>x.id===e.id))project.entities.push(e);}
 }
}
export async function loadChibiBeasts(){
 const assets=beastPreviewAssets(),list=Object.values(assets);
 for(let offset=0;offset<list.length;offset+=8)await Promise.all(list.slice(offset,offset+8).map(async a=>{const r=await fetch(a.dataUri);if(!r.ok)throw new Error('Не удалось загрузить зверя: '+a.name);const blob=await r.blob();a.dataUri=await new Promise<string>((resolve,reject)=>{const reader=new FileReader();reader.onload=()=>resolve(String(reader.result));reader.onerror=()=>reject(new Error('Не удалось прочитать кадр'));reader.readAsDataURL(blob);});}));
 return (project:Project)=>addChibiBeasts(project,assets);
}
