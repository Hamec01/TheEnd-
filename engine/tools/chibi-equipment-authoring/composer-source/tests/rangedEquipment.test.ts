// @vitest-environment jsdom
import { it,expect } from 'vitest';
import { readFileSync,writeFileSync,mkdirSync } from 'node:fs';
import { resolve } from 'node:path';
import { Resvg } from '@resvg/resvg-js';
import { TOKEN_MODULES,tokenItems,tokenTemplate,tokenClips,tokenEntity,tokenPreviewAssets } from '../src/data/chibiTokenPack';
import { evaluateExportScene,composeFrameSvg } from '../src/lib/exportFrames';
import { createSvgAssetRegistry,visualSvg } from '../src/lib/visualRenderer';
import { setVisualResources } from '../src/lib/visualContent';
import { buildAnimationReview } from '../src/lib/animationReview';
import { rangedPhase } from '../src/lib/rangedAttachment';
import { RANGED_MODELS,RANGED_CLIPS } from '../src/data/tokenRangedEquipment';
import { inverse,multiply,worldBoneToMatrix } from '../src/lib/matrixUtils';
import { ProjectSchema } from '../src/domain/schema';

it('loads, releases and reloads a bolt without a visible duplicate',()=>{
 const motion={kind:'crossbow' as const,role:'string' as const,width:132,height:65,clips:['crossbow_shoot_reload']};
 const phase=(f:number)=>rangedPhase(motion,{clip:{name:'crossbow_shoot_reload',durationMs:2600},timeMs:f*2600} as never);
 expect(phase(.1).loaded).toBe(true);expect(phase(.31).flying).toBe(true);expect(phase(.5).loaded).toBe(false);expect(phase(.6).draw).toBeGreaterThan(0);expect(phase(.95).loaded).toBe(true);
});

it.skipIf(!process.env.EQUIPMENT_VALIDATE_FINAL)('preserves editable attachment motion, hand visibility and references in the final portable project',()=>{
 const original=JSON.parse(readFileSync('D:/TheEnd/engine/assets/chibi-equipment-v1/animation-review/asset-composer-project.json','utf8'));
 const saved=ProjectSchema.parse(JSON.parse(JSON.stringify(original)));
 expect(saved.entities).toHaveLength(38);
 expect(saved.entities.some(e=>e.id===saved.activeEntityId)).toBe(true);
 for(const id of Object.keys(RANGED_MODELS)){
   const before=original.items.find((i:{id:string})=>i.id==='token_item_'+id),after=saved.items.find(i=>i.id===before.id)!;
   expect(after.parts!.map(p=>p.rangedMotion)).toEqual(before.parts.map((p:{rangedMotion:unknown})=>p.rangedMotion));
   expect(after.parts!.some(p=>p.rangedMotion?.role==='support')).toBe(true);
 }
 expect(saved.items.find(i=>i.id==='token_item_materials_drum')!.parts!.find(p=>p.id==='drum-striking-hand')!.visibleInClips).toEqual(['drum_play']);
 for(const e of saved.entities)expect(saved.animationClips.some(c=>c.id===e.activeAnimationClipId),e.name).toBe(true);
});

it.skipIf(!process.env.RANGED_REVIEW)('authors and exports editable shooting cycles and inspects every equipped action',()=>{
 const folder=resolve('public/asset-packs/chibi-tokens-v1'),out=resolve(process.env.RANGED_REVIEW!);mkdirSync(out,{recursive:true});
 const assets=tokenPreviewAssets();for(const a of Object.values(assets))a.dataUri='data:image/png;base64,'+readFileSync(resolve(folder,a.dataUri.split('/').at(-1)!)).toString('base64');
 const hands=JSON.parse(readFileSync(resolve(folder,'../chibi-hands-v1/manifest.json'),'utf8'));
 for(const a of hands.assets.filter((a:{palette:string})=>a.palette==='cloth'))assets[a.id]={id:a.id,name:a.id,width:128,height:128,mimeType:'image/png',dataUri:'data:image/png;base64,'+readFileSync(resolve(folder,'../chibi-hands-v1',a.file)).toString('base64')};
 const resources={assets,documents:[]};setVisualResources(resources);
 const t=tokenTemplate(1),clips=tokenClips(t.id),items=tokenItems();
 const project=JSON.parse(readFileSync(resolve(folder,'asset-composer-project.json'),'utf8'));
 Object.assign(project,{name:'THE END · оружие и рабочие анимации',assets,templates:[t],items,animationClips:clips,entities:[],itemFitProfiles:[],stateMachines:[]});
 const actor=(id:string,name:string)=>tokenEntity(name,1,{token_eyes:'face_1',token_hair:'hair_1',token_nose:'face_9',token_torso:'clothes_1',token_main:id},name);
 const reports:unknown[]=[];
 for(const [id,kind] of Object.entries(RANGED_MODELS)){
  if(process.env.RANGED_ONLY&&id!==process.env.RANGED_ONLY)continue;
  const clip=clips.find(c=>c.name===RANGED_CLIPS[kind])!;expect(clip).toBeDefined();
  const e=actor(id,clip.name);
  const m=TOKEN_MODULES.find(m=>m.id===id)!;
  project.entities.push(e);
  const review=buildAnimationReview({entity:e,template:t,clips,clip,items,options:{mode:'rig',showEquipment:true,markers:true,depthShading:true}});
  for(const sheet of review.sheets)writeFileSync(resolve(out,id+'-'+sheet.facing+'-review.png'),new Resvg(sheet.svg,{fitTo:{mode:'width',value:960}}).render().asPng());
  writeFileSync(resolve(out,id+'-review.json'),JSON.stringify(review.report,null,2));
  const frameCount=process.env.RANGED_SNAPSHOT?1:Math.ceil(clip.durationMs*clip.fps/1000),cols=8,cell=512,frameImages:string[]=[];
  const part=items.find(i=>i.id==='token_item_'+id)!.parts![0];
  for(const view of ['right','left'] as const){
   const who=structuredClone(e);who.id+='-'+view;who.appearance!.view=view;project.entities.push(who);
   const frameDir=resolve(out,id+'-'+view);mkdirSync(frameDir,{recursive:true});
   for(let frame=0;frame<frameCount;frame++){
    const timeMs=frame*1000/clip.fps,scene=evaluateExportScene(who,t,clips,items,[],{key:id,clip,frame,timeMs},undefined,resources);
    const owned=scene.visuals.filter(v=>v.itemId==='token_item_'+id);expect(owned.length).toBeGreaterThanOrEqual(4);expect(owned.length).toBeLessThanOrEqual(5);
    expect(owned.every(v=>v.worldMatrix.every(Number.isFinite))).toBe(true);
    const svg=composeFrameSvg(scene,{x:-160,y:-290,size:570},512);
    if(frame===0&&view==='right'){writeFileSync(resolve(out,id+'-scene.svg'),svg);writeFileSync(resolve(out,id+'-hands.json'),JSON.stringify(scene.visuals.filter(v=>v.entityVisualId).map(v=>({...v,assetResources:undefined})),null,2));}
    writeFileSync(resolve(frameDir,String(frame).padStart(3,'0')+'.png'),new Resvg(svg).render().asPng());
    if(view==='right'){
     const inv=inverse(worldBoneToMatrix(scene.skeleton.bones.get('token_weapon')!));
     const isolated={...scene,visuals:owned.map(v=>({...v,worldMatrix:multiply(inv,v.worldMatrix)}))};
     if(frame===0&&kind==='crossbow'){
       const reg=createSvgAssetRegistry('crossbow_inventory');
       const art=isolated.visuals.filter(v=>!v.partId?.includes('hand')&&v.partId!=='ranged-support').map(v=>visualSvg(v,4,reg)).join('');
       const svg=`<svg xmlns="http://www.w3.org/2000/svg" width="528" height="260" viewBox="-52 -38 132 65">${reg.definitions()}${art}</svg>`;
       const padded=svg.replace('width="528" height="260" viewBox="-52 -38 132 65"','width="544" height="276" viewBox="-54 -40 136 69"');
       writeFileSync(resolve(folder,'materials_crossbow.png'),new Resvg(padded).render().asPng());
       writeFileSync(resolve(out,'../item_crossbow.png'),new Resvg(padded).render().asPng());
       writeFileSync(resolve(folder,'modules/materials_crossbow.svg'),svg);
       writeFileSync(resolve(folder,'modules/materials_crossbow.png'),new Resvg(svg).render().asPng());
     }
     const svg=composeFrameSvg(isolated,{x:part.localTransform.x-70,y:part.localTransform.y-8,size:cell},cell);
     if(frame===0){writeFileSync(resolve(out,id+'-rest.png'),new Resvg(svg).render().asPng());writeFileSync(resolve(out,id+'-rest.svg'),svg);}
     frameImages.push(new Resvg(svg).render().asPng().toString('base64'));
    }
   }
  }
  const rows=Math.ceil(frameCount/cols),packed=frameImages.map((b,i)=>`<image x="${i%cols*cell}" y="${Math.floor(i/cols)*cell}" width="${cell}" height="${cell}" href="data:image/png;base64,${b}"/>`).join('');
  const atlas='ranged-motion-'+id;
  writeFileSync(resolve(folder,atlas+'.png'),new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="${cols*cell}" height="${rows*cell}">${packed}</svg>`).render().asPng());
  reports.push({id,clip:clip.name,atlas,file:atlas+'.png',width:cols*cell,height:rows*cell,fps:clip.fps,frames:Array.from({length:frameCount},(_,i)=>({rect:[i%cols*cell,Math.floor(i/cols)*cell,cell,cell],local:[1,0,0,1,part.localTransform.x-70,part.localTransform.y-8],size:[cell,cell]}))});
 }
 for(const [id,name] of [['materials_dagger','sword_attack'],['materials_staff','staff_walk'],['materials_wand','wand_cast'],['materials_sickle','sickle_harvest'],['materials_drum','drum_play'],['materials_bound_shield','shield_block'],['materials_metal_shield','shield_block']]){
  const clip=clips.find(c=>c.name===name)!;expect(clip,id).toBeDefined();
  const off=id.includes('shield')||id.includes('drum'),e=actor(off?'materials_dagger':id,name);if(off)e.slots=e.slots.map(s=>s.slotId==='token_off'?{...s,itemId:'token_item_'+id}:id==='materials_drum'&&s.slotId==='token_main'?{...s,itemId:null}:s);project.entities.push(e);
  const review=buildAnimationReview({entity:e,template:t,clips,clip,items,options:{mode:'rig',showEquipment:true,markers:true,depthShading:true}});
  for(const sheet of review.sheets)writeFileSync(resolve(out,id+'-'+sheet.facing+'-review.png'),new Resvg(sheet.svg,{fitTo:{mode:'width',value:960}}).render().asPng());
  writeFileSync(resolve(out,id+'-review.json'),JSON.stringify(review.report,null,2));
 }
 project.activeEntityId=project.entities.find((e:{name:string})=>e.name==='crossbow_shoot_reload')?.id??project.entities[0].id;ProjectSchema.parse(project);
 writeFileSync(resolve(out,'asset-composer-project.json'),JSON.stringify(project));writeFileSync(resolve(out,'module-motions.json'),JSON.stringify(reports,null,2));
},900000);
