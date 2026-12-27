// @vitest-environment jsdom
import { it, expect } from 'vitest';
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { resolve } from 'node:path';
import { Resvg } from '@resvg/resvg-js';
import { TOKEN_MODULES, tokenItems, tokenEntity, tokenTemplate, tokenClips, tokenPreviewAssets, tokenRegion } from '../src/data/chibiTokenPack';
import { evaluateExportScene, composeFrameSvg } from '../src/lib/exportFrames';
import { setVisualResources } from '../src/lib/visualContent';
import { buildRigManifest } from '../src/lib/theEndRigPack';
import atlasData from '../public/asset-packs/chibi-tokens-v1/atlases.json';
import { contentSvg } from '../src/lib/visualRenderer';
import { ProjectSchema } from '../src/domain/schema';
import type { Entity, Template } from '../src/domain/types';

it.skipIf(!process.env.MATERIALS_EQUIPMENT_REVIEW)('renders current equipment and cloth hands using the native Composer scene',()=>{
 const folder=resolve('public/asset-packs/chibi-tokens-v1'),output=resolve(process.env.MATERIALS_EQUIPMENT_OUT!);mkdirSync(output,{recursive:true});
 const assets=tokenPreviewAssets();for(const a of Object.values(assets))a.dataUri='data:image/png;base64,'+readFileSync(resolve(folder,a.dataUri.split('/').at(-1)!)).toString('base64');
 const hands=JSON.parse(readFileSync(resolve(folder,'../chibi-hands-v1/manifest.json'),'utf8'));
 for(const h of hands.assets.filter((h:{palette:string})=>h.palette==='cloth'))assets[h.id]={id:h.id,name:h.id,width:128,height:128,mimeType:'image/png',dataUri:'data:image/png;base64,'+readFileSync(resolve(folder,'../chibi-hands-v1',h.file)).toString('base64')};
 const resources={assets,documents:[]};setVisualResources(resources);
 const items=tokenItems(),template=tokenTemplate(),clips=tokenClips(template.id);
 const iconTemplate:Template={...structuredClone(template),id:'equipment-icon',name:'Значок украшения',bones:[template.bones[0]],baseBodyLayers:[],boneParts:[],slots:[{id:'token_icon',name:'Значок',boneId:'root',zIndex:0,allowedCategories:['ring'],required:false,defaultItemId:null}]};
 const project=JSON.parse(readFileSync(resolve(folder,'asset-composer-project.json'),'utf8'));
 Object.assign(project,{name:'THE END · примерка нового снаряжения',assets,templates:[template,iconTemplate],items,animationClips:clips,entities:[],itemFitProfiles:[],stateMachines:[]});
 const modules=TOKEN_MODULES.filter(m=>m.id.startsWith('materials_')),camera={x:-190,y:-280,size:380},cells:string[]=[],evidence:unknown[]=[];
 mkdirSync(resolve(folder,'modules'),{recursive:true});
 for(const m of modules){
  const [,,w,h]=atlasData[m.atlas].rects[m.index];
  const svg=`<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}">${contentSvg(tokenRegion(m.atlas,m.index,w,h,m.mirror),w,h,assets)}</svg>`;
  writeFileSync(resolve(folder,'modules',m.id+'.png'),new Resvg(svg).render().asPng());writeFileSync(resolve(folder,'modules',m.id+'.svg'),svg);
 }
 writeFileSync(resolve(folder,'modules.json'),JSON.stringify(TOKEN_MODULES,null,2));
 function clothHand(e:Entity){e.visuals=[{id:'cloth-hand',boneId:'token_weapon',content:{kind:'raster',assetId:'hand_grip_cloth_right'},metrics:{viewBoxX:0,viewBoxY:0,viewBoxWidth:128,viewBoxHeight:128,visualMinX:0,visualMinY:0,visualWidth:128,visualHeight:128},pivot:{x:63,y:70,preset:'custom'},localTransform:{x:e.slots.some(s=>s.itemId==='token_item_materials_long_bow')?35:0,y:e.slots.some(s=>s.itemId==='token_item_materials_long_bow')?-42:0,rotation:0,scaleX:.23,scaleY:.23},zIndex:-580}];}
 for(const [i,m] of modules.entries())for(const [j,view] of (['right','left'] as const).entries()){
  const icon=m.slot==='token_icon',entity=tokenEntity(m.name+' · '+view,0,{token_eyes:'eyes_fantasy_2',token_mouth:'lips_fantasy_0',token_nose:'noses_extra_0',token_hair:'hair_fantasy_0',token_torso:'clothes_1',token_main:'materials_dagger',[m.slot]:m.id},'idle');entity.appearance!.view=view;
  if(icon){entity.templateId=iconTemplate.id;entity.slots=[{slotId:'token_icon',itemId:'token_item_'+m.id,paletteOverride:{},attachmentOverride:{}}];entity.appearance=undefined;entity.activeAnimationClipId=null;}else clothHand(entity);
  project.entities.push(entity);
  const scene=evaluateExportScene(entity,icon?iconTemplate:template,icon?[]:clips,items,[],{key:m.id,clip:icon?null:clips.find(c=>c.name==='idle')!,frame:0,timeMs:0},undefined,resources),worn=scene.visuals.find(v=>v.itemId==='token_item_'+m.id);
  expect(worn,m.id).toBeDefined();expect(worn!.worldMatrix.every(Number.isFinite),m.id).toBe(true);
  const svg=composeFrameSvg(scene,icon?{x:-45,y:-45,size:90}:camera,320);writeFileSync(resolve(output,m.id+'-'+view+'.png'),new Resvg(svg).render().asPng());
  cells.push(`<g transform="translate(${j*320} ${i*348})">${svg}<text x="8" y="340" fill="#eee" font-size="14">${m.name} · ${view}</text></g>`);evidence.push({id:m.id,view,matrix:worn!.worldMatrix,bounds:worn!.worldBounds});
 }
 writeFileSync(resolve(output,'fitting.png'),new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="640" height="${modules.length*348}"><rect width="100%" height="100%" fill="#292929"/>${cells.join('')}</svg>`).render().asPng());
 for(const view of ['right','left'] as const){
  const actor=tokenEntity('Новый кинжал, щит и тканевые перчатки · '+view,0,{token_eyes:'eyes_fantasy_2',token_mouth:'lips_fantasy_0',token_nose:'noses_extra_0',token_hair:'hair_fantasy_0',token_torso:'clothes_1',token_headgear:'helmets_3',token_main:'materials_dagger',token_off:'materials_bound_shield'},'idle');actor.appearance!.view=view;clothHand(actor);project.entities.push(actor);
  const scene=evaluateExportScene(actor,template,clips,items,[],{key:view,clip:clips.find(c=>c.name==='idle')!,frame:0,timeMs:0},undefined,resources);writeFileSync(resolve(output,'equipped-'+view+'.png'),new Resvg(composeFrameSvg(scene,camera,640)).render().asPng());
 }
 project.activeEntityId=project.entities.find((e:Entity)=>e.name.startsWith('Длинный лук')&&e.appearance?.view==='right')!.id;ProjectSchema.parse(project);
 writeFileSync(resolve(output,'asset-composer-project.json'),JSON.stringify(project));writeFileSync(resolve(output,'fitting.json'),JSON.stringify(evidence,null,2));
 const icons=TOKEN_MODULES.filter(m=>m.slot==='token_icon');for(const m of icons)TOKEN_MODULES.splice(TOKEN_MODULES.indexOf(m),1);
 try{writeFileSync(resolve(output,'rig-modules.json'),JSON.stringify(buildRigManifest(items,resources,[]),null,2));}finally{TOKEN_MODULES.push(...icons);}
},120000);
