import type {AnimationClip, Bone, BoneTransform, Entity, Project, Template, VisualAsset, VisualContent} from '@/domain/types';
import {tokenClips, tokenEntity, tokenItems, tokenPreviewAssets, tokenTemplate, TOKEN_MODULES} from './chibiTokenPack';
import {CHIBI_HORSES, horsePreviewAssets, horseTemplate} from './chibiHorses';
import {TOKEN_WEAPON_ART, tokenWeaponArtPoint} from './chibiWeaponArt';

const BEAST='horse_common_bay_tack';
const N:BoneTransform={tx:0,ty:0,rotation:0,scaleX:1,scaleY:1};
type Pose=Partial<BoneTransform>;
type Key=readonly [number,number,number,number?]; // grip x, grip y, weapon angle, scale
export interface MountedAction {id:string;label:string;horse:string;duration?:number;loop?:boolean;weapon?:string;off?:string;kind?:'bow'|'block'|'bash'|'strike'|'lance';grips?:readonly Key[]}
export const MOUNTED_ACTIONS:MountedAction[]=[
 {id:'idle',label:'Верхом · покой',horse:'idle',loop:true},
 {id:'walk',label:'Верхом · шаг',horse:'walk',loop:true},
 {id:'trot',label:'Верхом · облегчённая рысь',horse:'trot',loop:true},
 {id:'run',label:'Верхом · галоп',horse:'run',loop:true},
 {id:'charge',label:'Верхом · натиск',horse:'charge',loop:true},
 {id:'stop',label:'Верхом · осаживание',horse:'stop'},
 {id:'jump',label:'Верхом · прыжок и приземление',horse:'jump'},
 {id:'rear',label:'Верхом · конь на дыбах',horse:'rear'},
 {id:'hurt',label:'Верхом · принятие удара',horse:'hurt'},
 {id:'spear',label:'Верхом · выпад копьём',horse:'run',duration:1150,weapon:'artalon_spear',kind:'strike',grips:[[72,-76,80],[50,-74,75],[48,-79,85],[140,-78,91],[119,-72,94],[72,-76,80]]},
 {id:'lance',label:'Верхом · копейный натиск',horse:'charge',duration:1500,weapon:'artalon_officer_spear',kind:'lance',grips:[[68,-55,38,2],[65,-50,76,2],[64,-51,88,2],[59,-51,91,2],[70,-50,89,2],[68,-55,38,2]]},
 {id:'bow',label:'Верхом · натяжение лука и выстрел',horse:'trot',duration:1900,weapon:'materials_long_bow',kind:'bow'},
 {id:'sword',label:'Верхом · рубка мечом сбоку',horse:'run',duration:1050,weapon:'swords_fantasy_3',kind:'strike',grips:[[78,-72,22],[118,-118,-25],[148,-153,-48],[165,-49,110],[112,-12,145],[78,-72,22]]},
 {id:'axe',label:'Верхом · тяжёлая рубка топором',horse:'run',duration:1350,weapon:'axes_fantasy_0',kind:'strike',grips:[[80,-68,12],[125,-119,-24],[153,-164,-42],[151,-39,103],[105,0,148],[80,-68,12]]},
 {id:'mace',label:'Верхом · удар булавой с отскоком',horse:'walk',duration:1400,weapon:'weapons_5',kind:'strike',grips:[[78,-68,15],[119,-113,-28],[144,-145,-48],[146,-29,115],[148,-58,78],[78,-68,15]]},
 {id:'shield',label:'Верхом · щит против копья',horse:'guard',duration:1400,weapon:'swords_fantasy_0',off:'materials_bound_shield',kind:'block',grips:[[78,-64,20],[81,-68,15],[85,-70,12],[80,-68,18],[82,-67,16],[78,-64,20]]},
 {id:'shield_bash',label:'Верхом · толчок щитом',horse:'walk',duration:1100,weapon:'swords_fantasy_0',off:'materials_bound_shield',kind:'bash',grips:[[78,-64,20],[80,-68,10],[82,-69,5],[88,-64,20],[82,-66,18],[78,-64,20]]},
 {id:'parry',label:'Верхом · парирование мечом',horse:'guard',duration:1100,weapon:'swords_fantasy_1',kind:'block',grips:[[78,-70,20],[121,-100,20],[140,-109,25],[128,-103,34],[125,-99,25],[78,-70,20]]},
];
const PHASE=[0,.22,.38,.50,.70,1];
const bone=(id:string,parentId:string|null,tx=0,ty=0):Bone=>({id,name:id,parentId,length:0,restPose:{...N,tx,ty}});
export const mountedTemplateId=(skin=1,beast=BEAST)=>`chibi_token_skin_mounted_${beast}_${skin}`;
export const mountedClipId=(id:string,skin=1,beast=BEAST)=>`${mountedTemplateId(skin,beast)}__mounted_${id}`;
export function mountedActionsFor(beast=BEAST):MountedAction[]{
 const species=CHIBI_HORSES.species.find(s=>s.id===beast);if(!species)throw new Error('Неизвестный конь: '+beast);
 const available=species.actions;
 const actions=MOUNTED_ACTIONS.filter(a=>a.duration||available.includes(a.horse)).map(a=>({...a,horse:available.includes(a.horse)?a.horse:a.horse==='guard'?'idle':'run'}));
 if(available.includes('kneel'))actions.push({id:'kneel',label:'Верхом · поклон Золотой Дюны',horse:'kneel'});
 return actions;
}
function motion(a:MountedAction,beast=BEAST){const m=CHIBI_HORSES.animations.find(m=>m.beast===beast&&m.action===a.horse);if(!m?.registration?.length)throw new Error('Нет покадровой посадки: '+beast+' '+a.horse);return m;}
function mix(a:number,b:number,t:number){return a+(b-a)*t;}
function phase(f:number,values:number[]){let i=0;while(i<PHASE.length-2&&f>PHASE[i+1])i++;const t=Math.max(0,Math.min(1,(f-PHASE[i])/(PHASE[i+1]-PHASE[i])));return mix(values[i],values[i+1],t*t*(3-2*t));}
function gripAt(a:MountedAction,f:number):Key {return [0,1,2,3].map(i=>phase(f,a.grips!.map(g=>g[i]??1))) as unknown as Key;}
function rotate(x:number,y:number,degrees:number){const r=degrees*Math.PI/180;return [x*Math.cos(r)-y*Math.sin(r),x*Math.sin(r)+y*Math.cos(r)] as const;}
/** Pack anchors mark the rear cantle, not the hollow where the rider sits. */
export function mountedSeatFit(beast=BEAST){const unit=100/CHIBI_HORSES.species.find(s=>s.id===beast)!.pixelsPerMetre;return {tx:18*unit,ty:14*unit};}
/** Seat coordinates are absolute in the authored horse frame, never added twice to rest. */
export function mountedRegistration(a:MountedAction,timeMs:number,beast=BEAST){
 const m=motion(a,beast),duration=a.duration??m.durationMs,unit=100/m.pixelsPerMetre;
 const time=a.duration||a.loop?timeMs%m.durationMs:Math.min(timeMs,Math.max(0,m.durationMs-.001));
 const i=Math.min(m.frames-1,Math.floor(time*m.fps/1000+1e-7)),r=m.registration![i];
 if(!r.saddle||!r.bit)throw new Error('Неполная регистрация '+m.id+' '+i);
 return {index:i,saddle:[(r.saddle[0]-256)*unit,(r.saddle[1]-336)*unit] as const,bit:[(r.bit[0]-256)*unit,(r.bit[1]-336)*unit] as const,tilt:r.saddleTiltDeg??0,duration};
}
/** Independent, phase-delayed rider response. No stretched head and no invented token limbs. */
export function mountedResponse(a:MountedAction,timeMs:number,beast=BEAST){
 const m=motion(a,beast),f=Math.min(1,timeMs/(a.duration??m.durationMs)),cycle=(timeMs/m.durationMs)*Math.PI*2;
 let lean=0,lift=0,slide=0,head=0;
 if(a.horse==='walk'){lean=2*Math.sin(cycle-.45);lift=-1.3*(1-Math.cos(cycle));}
 if(a.horse==='trot'){lean=4+3*Math.sin(cycle-.6);lift=-5*(1-Math.cos(cycle-.25));slide=2*Math.sin(cycle);}
 if(['run','charge'].includes(a.horse)){lean=(a.horse==='charge'?20:12)+7*Math.sin(cycle-.6);lift=-3-4*(1-Math.cos(cycle-.2));slide=2.5*Math.sin(cycle-.4);}
 if(a.id==='jump'){lean=phase(f,[8,26,38,30,16,8]);lift=phase(f,[-2,-6,-13,-10,2,-2]);slide=phase(f,[0,3,7,5,-2,0]);head=phase(f,[0,-3,-5,-3,3,0]);}
 if(a.id==='stop'){lean=phase(f,[10,-8,-18,-12,-3,0]);lift=phase(f,[-3,1,3,2,0,0]);}
 if(a.id==='rear'){lean=phase(f,[0,10,24,28,12,0]);lift=phase(f,[0,-2,-5,-5,-2,0]);}
 if(a.id==='hurt'){lean=phase(f,[0,-8,-14,-6,3,0]);slide=phase(f,[0,-3,-5,-2,1,0]);}
 if(a.id==='kneel'){lean=phase(f,[0,-3,-8,-5,2,0]);lift=phase(f,[0,1,3,2,0,0]);}
 if(a.kind==='strike'){lean+=phase(f,[0,-5,-8,12,7,0]);slide+=phase(f,[0,-2,-3,4,2,0]);}
 if(a.kind==='lance')lean+=phase(f,[0,4,8,-2,5,0]);
 if(a.kind==='bow'){lean=3+Math.sin(cycle-.5)*1.5;lift=-2-Math.cos(cycle)*1.2;}
 if(a.kind==='block')lean=phase(f,[0,-3,-5,-13,-6,0]);
 if(a.kind==='bash')lean+=phase(f,[0,-7,-9,16,6,0]);
 return {lean,lift,slide,head:head-lean*.72};
}
function sampleTimes(a:MountedAction,beast=BEAST){
 const m=motion(a,beast),d=a.duration??m.durationMs,ts=new Set([0,d-.001,d]);
 for(let i=0;i<Math.ceil(d*24/1000);i++)ts.add(i*1000/24);
 for(let t=1000/m.fps;t<d;t+=1000/m.fps){ts.add(t-.001);ts.add(t);}
 return [...ts].sort((a,b)=>a-b);
}
function handPoint(a:MountedAction,f:number){
 if(a.kind==='bow')return [26,-5] as const; // reins rest on the pommel; both hands work the bow
 if(a.off)return [phase(f,[43,84,96,81,91,43]),phase(f,[-57,-73,-77,-69,-73,-57])] as const;
 return [44, -54] as const;
}
function reinSvg(a:MountedAction,time:number,beast=BEAST){
 const reg=mountedRegistration(a,time,beast),response=mountedResponse(a,time,beast),p=handPoint(a,time/reg.duration);
 const tilt=reg.tilt*.15+response.lean;
 const [hx,hy]=rotate(p[0],p[1],tilt);
 const fit=mountedSeatFit(beast);
 const [sx,sy]=rotate(fit.tx+response.slide,fit.ty-6+response.lift,reg.tilt);
 const x=reg.saddle[0]+sx+hx,y=reg.saddle[1]+sy+hy;
 const [bx,by]=reg.bit;const sag=a.kind==='bow'?30:12;
 const path=`M${bx+50} ${by+380} Q${(bx+x)/2+50} ${Math.max(by,y)+sag+380} ${x+50} ${y+380}`;
 return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 300 320"><path d="${path}" fill="none" stroke="#24170e" stroke-width="3.4" stroke-linecap="round"/><path d="${path}" fill="none" stroke="#8d643b" stroke-width="1.5" stroke-linecap="round"/></svg>`;
}
export function mountedTemplate(skin=1,beast=BEAST):Template {
 const t=tokenTemplate(skin),horse=horseTemplate(beast);
 t.id=mountedTemplateId(skin,beast);t.name='Чиби · всадник · '+CHIBI_HORSES.species.find(s=>s.id===beast)!.name;
 t.description='Готовый чиби-токен и рисованный конь: седло, независимый корпус, голова, хват и повод. Без добавления анатомии к токену.';
 t.bones=[bone('mount_root',null),bone('mount_seat','mount_root'),bone('mount_bit','mount_root'),...t.bones];
 t.bones.find(b=>b.id==='root')!.parentId='mount_seat';
 Object.assign(t.bones.find(b=>b.id==='root')!.restPose,mountedSeatFit(beast));
 t.bones.find(b=>b.id==='token_weapon')!.restPose.tx=10;
 t.bones.push(bone('mount_rein_hand','root'),bone('mount_weapon_hand','token_weapon'),bone('mount_reins','mount_root'));
 const horsePart=structuredClone(horse.boneParts![0]);Object.assign(horsePart,{id:'mounted_horse',boneId:'mount_root',zOffset:-930});
 const reinAttachments:Record<string,VisualContent>={};
 for(const a of mountedActionsFor(beast))sampleTimes(a,beast).forEach((time,i)=>{reinAttachments[a.id+'_'+i]={kind:'vector',svgData:reinSvg(a,time,beast)};});
 t.boneParts!.unshift(horsePart);
 t.boneParts!.push({id:'mounted_reins',boneId:'mount_reins',content:reinAttachments.idle_0,attachments:reinAttachments,attachmentFrameMode:'preserve',naturalWidth:300,naturalHeight:320,localX:100,localY:-220,zOffset:-620},
  ...['rein','weapon'].map((role,i)=>({id:'mounted_'+role+'_hand',boneId:'mount_'+role+'_hand',content:{kind:'raster' as const,assetId:'mounted_hand_leather'},naturalWidth:38,naturalHeight:38,localX:0,localY:0,zOffset:-599+i})));
 t.previewWidth=680;t.previewHeight=650;return t;
}
export function mountedClips(skin=1,beast=BEAST):AnimationClip[]{
 return mountedActionsFor(beast).map(a=>{
  const m=motion(a,beast),durationMs=a.duration??m.durationMs,ts=sampleTimes(a,beast),tracks:Record<string,{timeMs:number;easing:'linear';transform:BoneTransform}[]>={};
  const add=(id:string,timeMs:number,p:Pose)=>{(tracks[id]??=[]).push({timeMs,easing:'linear',transform:{...N,...p}});};
  const bow=a.kind==='bow'?tokenClips(tokenTemplate(skin).id).find(c=>c.name==='longbow_shoot')!:null;
  for(const time of ts){
   const r=mountedRegistration(a,time,beast),p=mountedResponse(a,time,beast),f=time/durationMs;
   add('mount_seat',time,{tx:r.saddle[0],ty:r.saddle[1],rotation:r.tilt});
   add('mount_bit',time,{tx:r.bit[0],ty:r.bit[1]});
   // Counter most of the horse pitch; the rider's lean is a separately authored signal.
   add('root',time,{tx:p.slide,ty:-6+p.lift,rotation:-r.tilt*.85+p.lean});
   add('head',time,{rotation:p.head});
   const hp=handPoint(a,f);add('mount_rein_hand',time,{tx:hp[0],ty:hp[1],rotation:-45,scaleX:a.kind==='bow'?0:1,scaleY:a.kind==='bow'?0:1});
   if(a.grips){
    const g=gripAt(a,f),mod=TOKEN_MODULES.find(m=>m.id===a.weapon)!,art=TOKEN_WEAPON_ART[mod.id];
    const ap=art?tokenWeaponArtPoint(mod.id,art.grip):[.5,.85];
    const gx=mod.x-mod.width/2+ap[0]*mod.width,gy=mod.y-mod.height/2+ap[1]*mod.height;
    const [rx,ry]=rotate(gx*g[3]!,gy*g[3]!,g[2]);
    add('token_weapon',time,{tx:g[0]-10-rx,ty:g[1]+63-ry,rotation:g[2],scaleX:g[3],scaleY:g[3]});
    add('mount_weapon_hand',time,{tx:gx,ty:gy,rotation:-50,scaleX:1/g[3]!,scaleY:1/g[3]!});
   }else add('mount_weapon_hand',time,{scaleX:0,scaleY:0});
   if(a.off)add('token_offhand',time,{tx:hp[0]+54,ty:hp[1]+58,rotation:phase(f,[0,-8,-12,-4,-9,0])});
  }
  const clip:AnimationClip={id:mountedClipId(a.id,skin,beast),templateId:mountedTemplateId(skin,beast),name:bow?'longbow_shoot':'mounted_'+a.id,label:a.label,skeletonFamily:'chibi_token_v1',durationMs,fps:24,loops:!!a.loop,
   layers:[{mask:'full_body',tracks:Object.entries(tracks).map(([boneId,keyframes])=>({boneId,keyframes}))}],
   equipmentDepth:['token_main','token_off','token_projectile'].map(slotId=>({slotId,keyframes:[{timeMs:0,slot:'EQUIPMENT_FRONT'}]})),
   attachments:[{boneId:'mount_root',keyframes:ts.map(timeMs=>({timeMs,name:a.horse+'_'+mountedRegistration(a,timeMs,beast).index}))},{boneId:'mount_reins',keyframes:ts.map((timeMs,i)=>({timeMs,name:a.id+'_'+i}))}],
   reviewMarkers:(a.id==='jump'?[0,.14,.29,.43,.57,.71,.86,1]:a.kind==='bow'?[0,.18,.58,.62,.70,.83,1]:PHASE).map((f,i)=>({timeMs:f*durationMs,label:a.id==='jump'?['Подход','Отталкивание','Подъём','Полёт','Спуск','Приземление','Амортизация','Восстановление'][i]:a.kind==='bow'?['Готовность','Стрела','Натяг','Спуск','Полёт стрелы','Доводка','Возврат'][i]:['Готовность','Подготовка','Вершина','Контакт / толчок','Амортизация','Возврат'][i]}))};
  if(bow){const tracks=structuredClone(bow.layers.flatMap(l=>l.tracks));for(const t of tracks)if(t.boneId==='token_weapon')for(const k of t.keyframes)k.transform.tx+=65;clip.layers[0].tracks.push(...tracks);}
  return clip;
 });
}
export function mountedEntity(actionId='run',skin=1,view:'right'|'left'='right',beast=BEAST):Entity {
 const a=mountedActionsFor(beast).find(a=>a.id===actionId)!;
 const e=tokenEntity(a.label,skin,{token_hair:'hair_0',token_eyes:'face_0',token_torso:'clothes_1',...(a.weapon?{token_main:a.weapon}:{}),...(a.off?{token_off:a.off}:{})});
 e.id=mountedClipId(actionId,skin,beast)+'__'+view;e.name+=' · '+CHIBI_HORSES.species.find(s=>s.id===beast)!.name;e.templateId=mountedTemplateId(skin,beast);e.activeAnimationClipId=mountedClipId(actionId,skin,beast);e.appearance!.view=view;return e;
}
export function mountedAssets(beast=BEAST):Record<string,VisualAsset>{return {...tokenPreviewAssets(),...horsePreviewAssets(beast),mounted_hand_leather:{id:'mounted_hand_leather',name:'Готовая ладонь в кожаной перчатке',width:128,height:128,mimeType:'image/png',dataUri:import.meta.env.BASE_URL+'asset-packs/chibi-hands-v1/grip_leather_right.png'}};}
export function addMountedRiders(p:Project,assets:Record<string,VisualAsset>,beast=BEAST){
 p.assets??={};for(const [id,a] of Object.entries(assets))p.assets[id]??=a;
 const t=mountedTemplate(1,beast);if(!p.templates.some(x=>x.id===t.id))p.templates.push(t);
 for(const c of mountedClips(1,beast))if(!p.animationClips.some(x=>x.id===c.id))p.animationClips.push(c);
 for(const a of mountedActionsFor(beast)){const e=mountedEntity(a.id,1,'right',beast);if(!p.entities.some(x=>x.id===e.id))p.entities.push(e);}
 for(const i of tokenItems())if(!p.items.some(x=>x.id===i.id))p.items.push(i);
}
export async function loadMountedRiders(beast=BEAST){
 const assets=mountedAssets(beast),list=Object.values(assets);
 for(let offset=0;offset<list.length;offset+=8)await Promise.all(list.slice(offset,offset+8).map(async a=>{
  const response=await fetch(a.dataUri);if(!response.ok)throw new Error('Не удалось загрузить '+a.name);
  const bytes=new Uint8Array(await response.arrayBuffer());let binary='';for(let i=0;i<bytes.length;i+=8192)binary+=String.fromCharCode(...bytes.subarray(i,i+8192));
  a.dataUri='data:image/png;base64,'+btoa(binary);
 }));
 return (project:Project)=>addMountedRiders(project,assets,beast);
}
