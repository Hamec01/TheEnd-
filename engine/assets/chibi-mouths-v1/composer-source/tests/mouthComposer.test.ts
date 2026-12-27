// @vitest-environment jsdom
import {it,expect} from 'vitest';
import {readFileSync,writeFileSync,mkdirSync} from 'node:fs';
import {resolve} from 'node:path';
import {Resvg} from '@resvg/resvg-js';
import {TOKEN_MODULES,tokenItems,tokenEntity,tokenTemplate,tokenClips,tokenPreviewAssets,refreshTokenPackDefinitions} from '../src/data/chibiTokenPack';
import {TOKEN_ANIMATIONS} from '../src/data/chibiTokenAnimations';
import {PAINTED_MOUTHS,MOUTH_POSES} from '../src/data/chibiMouths';
import {DEFAULT_TOKEN_FACE,tokenExpressionAt} from '../src/lib/chibiFace';
import {setVisualResources} from '../src/lib/visualContent';
import {evaluateExportScene,composeFrameSvg} from '../src/lib/exportFrames';
import {createSvgAssetRegistry} from '../src/lib/visualRenderer';
import {ProjectSchema} from '../src/domain/schema';
import {buildAnimationReview} from '../src/lib/animationReview';
import {buildRigMouthSheet,RIG_MOUTH_STATES} from '../src/lib/theEndRigMouths';
import {buildRigAnimations} from '../src/lib/theEndRigPack';

it('gives legacy chibi a visible default mouth, with an explicit opt-out, and keeps each painted style through every phoneme',()=>{
 const t=tokenTemplate(1),clips=tokenClips(t.id),items=tokenItems(),assets=tokenPreviewAssets();setVisualResources({assets,documents:[]});
 const actor=tokenEntity('Legacy mouthless',1,{}),clip=clips.find(c=>c.name==='face_talk')!;
 const frame=(who=actor,timeMs=0)=>evaluateExportScene(who,t,clips,items,[],{key:'mouth',clip,timeMs,frame:timeMs*24/1000});
 expect(frame().visuals.some(v=>v.slotId==='token_mouth')).toBe(true);
 actor.appearance!.tokenFace={...DEFAULT_TOKEN_FACE,showMouth:false};expect(frame().visuals.some(v=>v.slotId==='token_mouth')).toBe(false);
 for(const style of PAINTED_MOUTHS){
   const who=tokenEntity(style.name,1,{token_mouth:style.id},'face_talk');
   const variants=new Set<string>();
   for(const time of [0,105,210,315,420,525]){
     const v=frame(who,time).visuals.find(v=>v.slotId==='token_mouth')!;expect(v.itemId).toBe('token_item_'+style.id);
     const content=JSON.stringify(v.content);expect(content).toContain('token_atlas_'+style.atlas);variants.add(content);
   }
   expect(variants.size).toBeGreaterThanOrEqual(5);
 }
 for(const emotion of ['angry','surprised','pain','disgust'] as const){
  actor.appearance!.tokenFace={...DEFAULT_TOKEN_FACE,emotion};expect(tokenExpressionAt(actor,{clip,timeMs:280}).emotion).toBe(emotion);
 }
});

it('exports real phoneme cells, keeps the head animation keys and excludes hidden mouths',()=>{
 const folder=resolve('public/asset-packs/chibi-tokens-v1'),assets=tokenPreviewAssets();
 for(const a of Object.values(assets))a.dataUri='data:image/png;base64,'+readFileSync(resolve(folder,a.dataUri.split('/').at(-1)!)).toString('base64');
 const resources={assets,documents:[]};setVisualResources(resources);
 const actor=tokenEntity('Export',1,{token_mouth:'mouth_peasant'},'face_talk');
 const sheet=buildRigMouthSheet(actor,[''],tokenItems(),resources);
 expect(Object.keys(sheet.frames)).toHaveLength(RIG_MOUTH_STATES.length+8);
 expect(sheet.frames['/neutral:a'].rect).not.toEqual(sheet.frames['/neutral:m'].rect);
 const pixels=new Resvg(sheet.svg).render().pixels;
 expect(pixels.some((p,i)=>i%4===3&&p>180)).toBe(true);
 const clips=buildRigAnimations('adult',['face_talk','face_angry','face_pain']) as Record<string,{faces:string[]}>;
 expect(new Set(clips.face_talk.faces).size).toBeGreaterThanOrEqual(6);
 expect(clips.face_talk.faces).toContain('neutral:a');expect(clips.face_angry.faces).toContain('angry:shout');expect(clips.face_pain.faces).toContain('pain:pain');
 actor.appearance!.tokenFace={...DEFAULT_TOKEN_FACE,showMouth:false};
 expect(buildRigMouthSheet(actor,[''],tokenItems(),resources).frames).toEqual({});
});

it.skipIf(!process.env.MOUTH_REVIEW)('authors and fits painted mouths on the real chibi in native Composer',()=>{
 const folder=resolve('public/asset-packs/chibi-tokens-v1'),out=resolve(process.env.MOUTH_REVIEW!);mkdirSync(out,{recursive:true});
 const assets=tokenPreviewAssets();for(const a of Object.values(assets))a.dataUri='data:image/png;base64,'+readFileSync(resolve(folder,a.dataUri.split('/').at(-1)!)).toString('base64');
 const resources={assets,documents:[]};setVisualResources(resources);
 const templates=[0,1,2,3].map(tokenTemplate),t=templates[1],clips=templates.flatMap(t=>tokenClips(t.id)),items=tokenItems();
 const project=JSON.parse(readFileSync(resolve(folder,'asset-composer-project.json'),'utf8'));
 Object.assign(project,{name:'THE END · рты и губы на чиби',assets,templates,items,animationClips:clips,itemFitProfiles:[],stateMachines:[]});
 const previews:ReturnType<typeof tokenEntity>[]=[];const registry=createSvgAssetRegistry('mouth-fitting');let cells='';
 const poses=[['neutral','idle'],['neutral','face_talk'],['angry','face_angry'],['surprised','face_surprised'],['pain','face_pain'],['disgust','face_disgust']] as const;
 for(const [col,style] of PAINTED_MOUTHS.entries())for(const [row,[emotion,name]] of poses.entries())for(const [dir,view] of (['right','left'] as const).entries()){
   const female=/female|full/.test(style.id),e=tokenEntity(style.name+' · '+(name==='face_talk'?'Речь':emotion)+' · '+view.toUpperCase(),1,{token_mouth:style.id,token_eyes:'eyes_fantasy_2',token_brows:'brows_extra_0',token_nose:'face_9',token_hair:female?'hair_5':'hair_0',token_torso:'clothes_1'},name,{},female?'female':'male');
   e.appearance!.view=view;e.appearance!.tokenFace={...DEFAULT_TOKEN_FACE,emotion};previews.push(e);
   const clip=clips.find(c=>c.templateId===t.id&&c.name===name)!,timeMs=name==='face_talk'?315:300;
   const scene=evaluateExportScene(e,t,clips,items,[],{key:'fit',clip,timeMs,frame:0},undefined,resources);
   expect(scene.visuals.some(v=>v.slotId==='token_mouth')).toBe(true);
   const svg=composeFrameSvg(scene,{x:-115,y:-250,size:280},200,registry),x=(col*2+dir)*200,y=row*224;
   cells+=`<g transform="translate(${x} ${y})">${svg}<text x="5" y="218" fill="#eee" font-size="11">${style.name} · ${emotion} · ${view}</text></g>`;
   if(row===1&&view==='right'&&process.env.MOUTH_REVIEW_FULL){
     const review=buildAnimationReview({entity:e,template:t,clips,clip,items,options:{mode:'rig',showEquipment:true,markers:true,depthShading:true}});
     for(const sheet of review.sheets)writeFileSync(resolve(out,style.id+'-'+sheet.facing+'-review.png'),new Resvg(sheet.svg,{fitTo:{mode:'width',value:960}}).render().asPng());
     writeFileSync(resolve(out,style.id+'-review.json'),JSON.stringify(review.report,null,2));
   }
 }
 const width=PAINTED_MOUTHS.length*400,height=poses.length*224;
 writeFileSync(resolve(out,'fitting.png'),new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="${width}" height="${height}">${registry.definitions()}<rect width="100%" height="100%" fill="#292d32"/>${cells}</svg>`).render().asPng());
 project.entities=[...project.entities.filter((e:{templateId:string})=>e.templateId.startsWith('chibi_token_skin_')),...previews];
 project.activeEntityId=previews.find(e=>e.name.includes('Мужской · тонкие')&&e.appearance?.view==='right'&&e.activeAnimationClipId?.endsWith('__face_talk'))!.id;
 const saved=ProjectSchema.parse(project);expect(saved.items.some(i=>i.id==='token_item_mouth_male_thin')).toBe(true);
 writeFileSync(resolve(out,'asset-composer-project.json'),JSON.stringify(project));writeFileSync(resolve(folder,'mouths-animated-project.json'),JSON.stringify(project));
 writeFileSync(resolve(out,'fitting.json'),JSON.stringify({styles:PAINTED_MOUTHS,poses:MOUTH_POSES,profileCount:2,actors:previews.map(e=>({id:e.id,name:e.name,clip:e.activeAnimationClipId}))},null,2));
 const frameDir=resolve(out,'animation-frames');mkdirSync(frameDir,{recursive:true});
 for(let frame=0;frame<51;frame++){
  const timeMs=frame*1000/12,segment=timeMs<2100?1:timeMs<2700?2:timeMs<3200?3:timeMs<3700?4:5;
  const start=[0,0,2100,2700,3200,3700][segment],reg=createSvgAssetRegistry('mouth-motion-'+frame);let art='';
  for(const [i,style] of PAINTED_MOUTHS.entries()){
   const who=previews.find(e=>e.name.startsWith(style.name+' · ' )&&e.appearance?.view==='right'&&e.activeAnimationClipId?.endsWith('__'+poses[segment][1]))!;
   const clip=clips.find(c=>c.id===who.activeAnimationClipId)!;
   const scene=evaluateExportScene(who,t,clips,items,[],{key:'motion',clip,timeMs:timeMs-start,frame},undefined,resources);
   art+=`<g transform="translate(${i%4*240} ${Math.floor(i/4)*256})">${composeFrameSvg(scene,{x:-115,y:-250,size:280},240,reg)}<text x="120" y="249" text-anchor="middle" fill="#ddd" font-size="10">${style.name}</text></g>`;
  }
  writeFileSync(resolve(frameDir,String(frame).padStart(3,'0')+'.png'),new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="960" height="512">${reg.definitions()}<rect width="100%" height="100%" fill="#292d32"/>${art}</svg>`).render().asPng());
 }
 for(const style of PAINTED_MOUTHS){
  const reg=createSvgAssetRegistry('skulls-'+style.id);let art='';
  for(const shape of [0,1,2,3])for(const [direction,view] of (['right','left'] as const).entries())for(const [row,mouthPose] of (['rest','shout'] as const).entries()){
   const who=tokenEntity(style.name,1,{token_headshape:`heads_${4+shape}`,token_mouth:style.id,token_eyes:'eyes_fantasy_2',token_brows:'brows_extra_0',token_nose:'face_9',token_torso:'clothes_1'});
   who.appearance!.view=view;who.appearance!.tokenFace={...DEFAULT_TOKEN_FACE,blink:false,mouthPose};
   const scene=evaluateExportScene(who,t,clips,items,[],{key:'skull',clip:null,timeMs:0,frame:0},undefined,resources);
   art+=`<g transform="translate(${(shape*2+direction)*200} ${row*235})">${composeFrameSvg(scene,{x:-115,y:-250,size:280},200,reg)}<text x="5" y="225" fill="#ddd" font-size="12">${shape} / ${view} / ${mouthPose}</text></g>`;
  }
  writeFileSync(resolve(out,style.id+'-skulls.png'),new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="1600" height="470">${reg.definitions()}<rect width="100%" height="100%" fill="#292d32"/>${art}</svg>`).render().asPng());
 }
},900000);

it.skipIf(!process.env.MOUTH_PACKAGE)('registers the reviewed mouths in the portable base project and animation catalog',()=>{
 const folder=resolve('public/asset-packs/chibi-tokens-v1');
 const project=JSON.parse(readFileSync(resolve(folder,'asset-composer-project.json'),'utf8'));
 const actors=JSON.stringify(project.entities);
 const itemIds=new Set(project.items.map((i:{id:string})=>i.id));project.items.push(...tokenItems().filter(i=>!itemIds.has(i.id)));
 const clipIds=new Set(project.animationClips.map((c:{id:string})=>c.id));
 for(const t of project.templates.filter((t:{skeletonFamily:string})=>t.skeletonFamily==='chibi_token_v1'))project.animationClips.push(...tokenClips(t.id).filter(c=>!clipIds.has(c.id)));
 for(const [id,a] of Object.entries(tokenPreviewAssets()))if(!project.assets[id])project.assets[id]={...a,dataUri:'data:image/png;base64,'+readFileSync(resolve(folder,a.dataUri.split('/').at(-1)!)).toString('base64')};
 refreshTokenPackDefinitions(project);
 expect(JSON.stringify(project.entities)).toBe(actors);ProjectSchema.parse(project);
 expect(project.items.some((i:{id:string})=>i.id==='token_item_mouth_peasant')).toBe(true);
 writeFileSync(resolve(folder,'asset-composer-project.json'),JSON.stringify(project));
 writeFileSync(resolve(folder,'animations.json'),JSON.stringify(TOKEN_ANIMATIONS,null,2));
});
