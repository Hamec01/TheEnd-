// @vitest-environment jsdom
import {it,expect} from 'vitest';
import {readFileSync,writeFileSync,mkdirSync} from 'node:fs';
import {resolve} from 'node:path';
import {Resvg} from '@resvg/resvg-js';
import {tokenEntity,tokenTemplate,tokenClips,tokenItems,tokenPreviewAssets} from '../src/data/chibiTokenPack';
import {useStore} from '../src/store';
import {ProjectSchema} from '../src/domain/schema';
import {evaluateExportScene,composeFrameSvg} from '../src/lib/exportFrames';
import {setVisualResources} from '../src/lib/visualContent';
import {createSvgAssetRegistry} from '../src/lib/visualRenderer';
import {buildAnimationReview} from '../src/lib/animationReview';
import type {VisualContent,BonePart,AnimationClip} from '../src/domain/types';

it.skipIf(!process.env.LEAP_GRASS_REVIEW)('previews the painted grass pair in native Composer at game scale on meadow and soil',()=>{
 const engine=resolve('D:/TheEnd/engine'),out=resolve(process.env.LEAP_GRASS_REVIEW!);mkdirSync(out,{recursive:true});
 const project=structuredClone(useStore.getState().project),assets=tokenPreviewAssets();
 for(const a of Object.values(assets))a.dataUri='data:image/png;base64,'+readFileSync(resolve('public/asset-packs/chibi-tokens-v1',a.dataUri.split('/').at(-1)!)).toString('base64');
 const add=(id:string,file:string)=>{const bytes=readFileSync(file);assets[id]={id,name:id,mimeType:'image/png',width:bytes.readUInt32BE(16),height:bytes.readUInt32BE(20),dataUri:'data:image/png;base64,'+bytes.toString('base64')};};
 add('leap_grass_crack',resolve(engine,'assets/skill-fx-v1/ground_crack_grass.png'));add('leap_grass_burst',resolve(engine,'assets/skill-fx-v1/ground_burst_grass.png'));
 for(let i=0;i<9;i++)add('leap_grass_frame_'+i,resolve(out,'frames','burst-'+String(i).padStart(2,'0')+'.png'));
 add('leap_meadow',resolve(engine,'assets/planetki/terrain/base/meadow.png'));add('leap_soil',resolve(engine,'assets/planetki/terrain/base/dirt.png'));
 const resources={assets,documents:[]};setVisualResources(resources);
 const t=tokenTemplate(1);t.id='leap_grass_review';t.name='Прыжок веры · примерка травы';t.description='Новые рисунки дёрна; исходный прыжок чиби без изменения траектории.96 пикселей на метр.Удар800мс;выброс9 кадров18fps;след3,5с.';
 for(const id of ['fx_floor','fx_crack','fx_burst'])t.bones.push({id,name:id,parentId:null,length:0,restPose:{tx:0,ty:0,rotation:0,scaleX:1,scaleY:1}});
 const unit=100/96,size=448*unit,empty:VisualContent={kind:'composite',width:448,height:448,children:[]};
 const burst=(i:number):VisualContent=>({kind:'raster',assetId:'leap_grass_frame_'+i});
 const crack:VisualContent={kind:'raster',assetId:'leap_grass_crack'};
 const part=(id:string,z:number,content:VisualContent,attachments:BonePart['attachments']):BonePart=>({id,boneId:id,content,naturalWidth:size,naturalHeight:size,localX:0,localY:(224-252)*unit,zOffset:z,attachments,attachmentFrameMode:'preserve'});
 const pattern=(id:string):VisualContent=>({kind:'vector',svgData:`<svg xmlns="http://www.w3.org/2000/svg" width="640" height="640" viewBox="0 0 640 640"><defs><pattern id="ground" width="64" height="64" patternUnits="userSpaceOnUse"><image href="${assets[id].dataUri}" width="64" height="64"/></pattern></defs><rect width="640" height="640" fill="url(#ground)"/></svg>`});
 t.boneParts!.push({id:'fx_floor',boneId:'fx_floor',content:pattern('leap_meadow'),naturalWidth:640,naturalHeight:640,localX:0,localY:0,zOffset:-3000,attachmentFrameMode:'preserve',attachments:{soil:pattern('leap_soil'),grass:pattern('leap_meadow')}},part('fx_crack',-990,empty,{fresh:crack,empty,...Object.fromEntries([.8,.6,.4,.2].map(a=>['fade'+a,{kind:'composite',width:size,height:size,children:[{content:crack,matrix:[1,0,0,1,0,0],opacity:a}]} as const]))}),part('fx_burst',-550,empty,{empty,...Object.fromEntries(Array.from({length:9},(_,i)=>['frame'+i,burst(i)]))}));
 const base=tokenClips(tokenTemplate(1).id).find(c=>c.name==='jump')!;
 const impact=800,clips:AnimationClip[]=['grass','soil'].map(background=>({...structuredClone(base),id:'leap_grass_'+background,name:'leap_grass_'+background,label:background==='grass'?'Трава · прыжок и удар':'Тёмная земля · прыжок и удар',templateId:t.id,durationMs:4300,fps:18,loops:false,attachments:[{boneId:'fx_floor',keyframes:[{timeMs:0,name:background}]},{boneId:'fx_crack',keyframes:[{timeMs:0,name:'empty'},{timeMs:impact,name:'fresh'},...[.8,.6,.4,.2].map((a,i)=>({timeMs:3300+i*250,name:'fade'+a})),{timeMs:4300,name:'empty'}]},{boneId:'fx_burst',keyframes:[{timeMs:0,name:'empty'},...Array.from({length:9},(_,i)=>({timeMs:impact+i*1000/18,name:'frame'+i})),{timeMs:1300,name:'empty'}]}],reviewMarkers:Array.from({length:9},(_,i)=>({timeMs:impact+i*1000/18,label:'Выброс '+(i+1)}))}));
 const actors=clips.map((clip,i)=>{const e=tokenEntity(i?'Травяной удар · на тёмной земле':'Травяной удар · на лугу',1,{token_eyes:'eyes_fantasy_2',token_brows:'brows_extra_0',token_nose:'face_9',token_mouth:'mouth_male_thin',token_hair:'hair_0',token_torso:'clothes_1',token_main:'axes_fantasy_0'});e.templateId=t.id;e.activeAnimationClipId=clip.id;return e;});
 Object.assign(project,{name:'THE END · Прыжок веры · трава · на согласование',assets,templates:[t],items:tokenItems(),animationClips:clips,entities:actors,activeEntityId:actors[0].id,stateMachines:[],itemFitProfiles:[]});
 ProjectSchema.parse(project);writeFileSync(resolve(out,'asset-composer-project.json'),JSON.stringify(project));
 if(!process.env.LEAP_MOTION_START)for(const [i,e] of actors.entries()){
  const c=clips[i],render=(timeMs:number)=>evaluateExportScene(e,t,clips,project.items,[],{key:'grass-fx',clip:c,timeMs,frame:timeMs*18/1000},undefined,resources);
  const previews=[0,800,855.56,911.12,966.67,1022.23,1077.78,1133.34,1188.89,1244.45,1800,4100];
  const reg=createSvgAssetRegistry('grass-phases-'+i);let cells='';
  for(const [n,time] of previews.entries())cells+=`<g transform="translate(${n%4*280} ${Math.floor(n/4)*300})">${composeFrameSvg(render(time),{x:-270,y:-300,size:540},280,reg)}<text x="8" y="294" fill="#ddd" font-size="12">${Math.round(time)} мс</text></g>`;
  writeFileSync(resolve(out,(i?'soil':'meadow')+'-contact.png'),new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="1120" height="900">${reg.definitions()}<rect width="100%" height="100%" fill="#222"/>${cells}</svg>`).render().asPng());
  const review=buildAnimationReview({entity:e,template:t,clips,clip:c,items:project.items,options:{mode:'rig',showEquipment:true,markers:true,depthShading:true}});
  for(const sheet of review.sheets)writeFileSync(resolve(out,(i?'soil':'meadow')+'-'+sheet.facing+'-review.png'),new Resvg(sheet.svg,{fitTo:{mode:'width',value:960}}).render().asPng());
  writeFileSync(resolve(out,(i?'soil':'meadow')+'-review.json'),JSON.stringify(review.report,null,2));
 }
 const frames=resolve(out,'motion');mkdirSync(frames,{recursive:true});
 for(let frame=Number(process.env.LEAP_MOTION_START??0);frame<32;frame++){
  const timeMs=frame*1000/18,reg=createSvgAssetRegistry('leap-grass-'+frame);let art='';
  for(const [i,e] of actors.entries()){const scene=evaluateExportScene(e,t,clips,project.items,[],{key:'motion',clip:clips[i],timeMs,frame},undefined,resources);art+=`<g transform="translate(${i*448} 0)">${composeFrameSvg(scene,{x:-270,y:-300,size:540},448,reg)}</g>`;}
  const svg=`<svg xmlns="http://www.w3.org/2000/svg" width="896" height="448">${reg.definitions()}${art}</svg>`;
  writeFileSync(resolve(frames,'current-frame.svg'),svg);
  expect(svg.match(/(?:matrix|translate|scale|rotate)\([^)]*(?:NaN|Infinity)[^)]*\)/g)).toBeNull();
  writeFileSync(resolve(frames,String(frame).padStart(3,'0')+'.png'),new Resvg(svg).render().asPng());
 }
 expect(assets.leap_grass_burst.width).toBe(4032);expect(assets.leap_grass_crack.height).toBe(448);
},900000);

