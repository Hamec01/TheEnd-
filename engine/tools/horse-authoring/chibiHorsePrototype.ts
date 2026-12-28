import type {AnimationClip,Template,Entity,VisualAsset,BoneTransform} from '@/domain/types';
import {TEMPLATES} from './templates';
import {PRESET_ANIMATIONS} from './presetAnimations';
import {tokenEntity} from './chibiTokenPack';
import pack from '../../public/asset-packs/horse-rig-v1/parts.json';

const neutral={tx:0,ty:0,rotation:0,scaleX:1,scaleY:1};
const B=(id:string,parentId:string|null,tx:number,ty:number,length=0)=>({id,name:id,parentId,restPose:{...neutral,tx,ty},length});
export function horsePrototypeTemplate():Template {
 const t=structuredClone(TEMPLATES.find(t=>t.id==='quadruped_side_v1')!);
 Object.assign(t,{id:'horse_common_bay',name:'Гнедая лошадь · проба',baseBodyLayers:[],thumbnailSvg:'',previewWidth:512,previewHeight:448,defaultFacing:'east'});
 t.bones=[B('root',null,0,0),B('body','root',0,-123),B('neck','body',55,-22),B('neck_upper','neck',20,-40),B('head','neck_upper',20,-25),B('jaw','head',4,22),B('ear_near','head',8,-30),B('ear_far','head',25,-35),B('eye','head',28,-4),B('forelock','head',10,-30),B('mane','neck_upper',-18,0),B('tail','body',-110,-22),B('tail_middle','tail',-12,33),B('tail_tip','tail_middle',-12,45),B('saddle','body',-5,-43),B('pack','body',-65,-36),B('bit','head',54,24)];
 const shapes:Record<string,[string,number,number,number,number,number]>={chest:['body',30,0,135,94,-20],rump:['body',-61,0,105,100,-21],neck_lower:['neck',13,-22,78,94,10],neck_upper:['neck_upper',10,-10,66,80,11],head:['head',25,12,78,76,15],jaw:['jaw',28,9,61,30,16],ear_near:['ear_near',0,-12,15,37,18],ear_far:['ear_far',0,-12,13,35,14],mane:['mane',-10,15,69,126,19],forelock:['forelock',10,0,55,36,21],eye:['eye',0,0,10,7,22],tail_base:['tail',-10,14,37,56,-30],tail_middle:['tail_middle',-8,24,36,66,-31],tail_tip:['tail_tip',-5,22,32,55,-32]};
 for(const side of ['l','r'])for(const kind of ['front','back']){
  const front=kind==='front',far=side==='r',id=kind+'_leg_'+side,art=(front?'front':'hind')+'_';
  t.bones.push(B(id,'body',(front?50:-65)+(far?14:0),front?14:12,47),B(id+'_lower',id,0,47,front?40:43),B(id+'_pastern',id+'_lower',0,front?40:43,17),B(id+'_hoof',id+'_pastern',0,17,10));
  const suffix=far?'far':'near',z=far?-45:-10;
  shapes[art+'upper_'+suffix]=[id,0,22,front?37:49,59,z];shapes[art+'lower_'+suffix]=[id+'_lower',0,20,front?24:29,53,z+.1];shapes[art+'pastern_'+suffix]=[id+'_pastern',0,8,23,29,z+.2];shapes[art+'hoof_'+suffix]=[id+'_hoof',3,0,30,20,z+.3];
 }
 t.boneParts=Object.entries(shapes).map(([id,[boneId,localX,localY,naturalWidth,naturalHeight,zOffset]])=>({id,boneId,content:{kind:'raster',assetId:'horse_'+id},localX,localY,naturalWidth,naturalHeight,zOffset,...(id==='eye'?{attachmentFrameMode:'preserve' as const,attachments:{open:{kind:'raster' as const,assetId:'horse_eye'},closed:{kind:'raster' as const,assetId:'horse_eyelid'}}}:{})}));
 t.slots=t.slots.map(s=>({...s,boneId:s.id==='quad_saddle'?'saddle':s.id.startsWith('quad_pack')?'pack':s.boneId}));t.anchors={saddle:{id:'saddle',boneId:'saddle',offsetX:0,offsetY:0,rotation:0},mouth:{id:'mouth',boneId:'bit',offsetX:0,offsetY:0,rotation:0}};return t;
}
export function horsePrototypeAssets():Record<string,VisualAsset>{return Object.fromEntries(Object.entries(pack.parts).map(([id,a])=>['horse_'+id,{id:'horse_'+id,name:id,mimeType:'image/png',width:a.width,height:a.height,dataUri:import.meta.env.BASE_URL+'asset-packs/horse-rig-v1/'+a.file}]));}
export function horsePrototypeEntity():Entity{const e=tokenEntity('Гнедая лошадь · проба',0,{});return {...e,id:'horse_common_bay',templateId:'horse_common_bay',species:'horse',entityType:'animal',activeAnimationClipId:'horse_common_bay__idle',slots:[],appearance:{...e.appearance!,view:'right',projection:'authored'}};}
const rad=Math.PI/180,deg=180/Math.PI;
/** Fixed-length two-segment legs; the pastern keeps each hoof level at contact. */
function legPose(dx:number,dy:number,l1:number,l2:number,bodyAngle:number):[number,number,number]{
 const d=Math.min(l1+l2-.03,Math.max(Math.abs(l1-l2)+.03,Math.hypot(dx,dy)));
 const a=Math.atan2(dy,dx)-Math.acos(Math.max(-1,Math.min(1,(d*d+l1*l1-l2*l2)/(2*d*l1))));
 const mx=l1*Math.cos(a),my=l1*Math.sin(a),b=Math.atan2(dy-my,dx-mx);return [a*deg-90,(b-a)*deg,-bodyAngle-(b*deg-90)];
}
export function horsePrototypeClips():AnimationClip[]{
 const original={idle:'quad_idle',walk:'quad_walk',run:'quad_gallop',rear:'quad_rear'};
 return (['idle','walk','run','rear'] as const).map(name=>{
  const source=structuredClone(PRESET_ANIMATIONS.find(c=>c.id===original[name])!);
  const durationMs={idle:3000,walk:1100,run:550,rear:1400}[name],samples=name==='idle'?24:32;
  const tracks:Record<string,{timeMs:number;transform:BoneTransform;easing:'linear'}[]>={};
  const put=(id:string,i:number,p:Partial<BoneTransform>)=>(tracks[id]??=[]).push({timeMs:Math.round(durationMs*i/samples),transform:{...neutral,...p},easing:'linear'});
  for(let i=0;i<=samples;i++){
   const f=i/samples,cycle=f===1?0:f,rear=name==='rear'?Math.sin(Math.PI*f)**2:0;
   const angle=name==='rear'?-50*rear:name==='run'?3*Math.sin(cycle*2*Math.PI):0;
   let bx=0,by=-123-(name==='idle'?.6*Math.sin(cycle*2*Math.PI):name==='walk'?1.5*Math.sin(cycle*4*Math.PI):name==='run'?5+5*Math.sin(cycle*4*Math.PI):0);
   if(name==='rear'){bx=-65-(-65*Math.cos(angle*rad)-12*Math.sin(angle*rad));by=-111-(-65*Math.sin(angle*rad)+12*Math.cos(angle*rad));}
   put('body',i,{tx:bx,ty:by+123,rotation:angle});put('neck',i,{rotation:name==='run'?6+4*Math.sin(cycle*2*Math.PI):-3*rear+1.5*Math.sin(cycle*2*Math.PI)});put('neck_upper',i,{rotation:-8*rear+1.5*Math.sin(cycle*2*Math.PI+.4)});put('head',i,{rotation:5*rear+(name==='walk'?2*Math.sin(cycle*2*Math.PI):0)});put('jaw',i,{rotation:rear*10});
   for(const [id,lag,amplitude] of [['tail',0,6],['tail_middle',.5,9],['tail_tip',1,12],['mane',.4,2],['forelock',.7,2]] as const)put(id,i,{rotation:amplitude*Math.sin(cycle*2*Math.PI-lag)-(name==='run'?8:0)});
   put('ear_near',i,{rotation:3*Math.sin(cycle*4*Math.PI)});put('ear_far',i,{rotation:5*Math.sin(cycle*2*Math.PI)});
   for(const side of ['l','r'])for(const kind of ['front','back']){
    const front=kind==='front',far=side==='r',id=kind+'_leg_'+side,hx=(front?50:-65)+(far?14:0),hy=front?14:12;
    let footX=hx,footY=-26;
    if(name==='walk'||name==='run'){
     const offset=name==='walk'?(front?.25:0)+(far?.5:0):(front?0:.5)+(far?.1:0),phase=(cycle+offset)%1,stance=name==='walk'?.65:.25;
     if(phase<stance)footX+=22-(phase/stance)*44;else{const swing=(phase-stance)/(1-stance);footX+=-22+44*swing;footY-=(name==='walk'?16:37)*Math.sin(Math.PI*swing);}
    }
    const tx=(footX-bx)*Math.cos(-angle*rad)-(footY-by)*Math.sin(-angle*rad),ty=(footX-bx)*Math.sin(-angle*rad)+(footY-by)*Math.cos(-angle*rad);
    const [upper,lower,pastern]=legPose(name==='rear'&&front?22*rear+tx-hx:tx-hx,name==='rear'&&front?ty-hy-42*rear:ty-hy,47,front?40:43,angle);
    put(id,i,{rotation:upper});put(id+'_lower',i,{rotation:lower});put(id+'_pastern',i,{rotation:pastern});
   }
  }
  return {...source,id:'horse_common_bay__'+name,templateId:'horse_common_bay',name,label:{idle:'Стоит',walk:'Шаг · четыре такта',run:'Галоп',rear:'На дыбы'}[name],durationMs,fps:24,loops:name!=='rear',layers:[{mask:'full_body',tracks:Object.entries(tracks).map(([boneId,keyframes])=>({boneId,keyframes}))}],attachments:[{boneId:'eye',keyframes:[{timeMs:0,name:'open'},...(name==='idle'?[{timeMs:1750,name:'closed'},{timeMs:1840,name:'open'}]:[])]}],reviewMarkers:[{timeMs:0,label:'Начало'},{timeMs:Math.round(durationMs*.5),label:name==='rear'?'На задних ногах':'Середина'},{timeMs:durationMs,label:'Возврат'}]};
 });
}
