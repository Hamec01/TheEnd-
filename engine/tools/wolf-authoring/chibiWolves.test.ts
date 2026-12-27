// @vitest-environment jsdom
import {it,expect} from 'vitest';
import {readFileSync,writeFileSync,mkdirSync} from 'node:fs';
import {resolve} from 'node:path';
import {createHash} from 'node:crypto';
import {Resvg} from '@resvg/resvg-js';
import {CHIBI_WOLVES as manifest,WOLF_COLORS,WOLF_ACTIONS,WOLF_ACTION_LABELS,wolfPreviewAssets,wolfTemplate,wolfClips,wolfEntity,addChibiWolves,wolfFrameId} from '../src/data/chibiWolves';
import {tokenEntity,tokenTemplate,tokenClips,tokenItems,tokenPreviewAssets} from '../src/data/chibiTokenPack';
import {useStore} from '../src/store';
import {ProjectSchema} from '../src/domain/schema';
import {getClipsForTemplate} from '../src/lib/animationCompatibility';
import {evaluateExportScene,composeFrameSvg,exportFramePlan} from '../src/lib/exportFrames';
import {setVisualResources} from '../src/lib/visualContent';
import {createSvgAssetRegistry} from '../src/lib/visualRenderer';
import {buildAnimationReview} from '../src/lib/animationReview';
import {XRAY_UNSUPPORTED} from '../src/lib/animationXRay';
import type {VisualAsset} from '../src/domain/types';

const extra=['idle','walk','hurt','eat'];
function nativeProject(){
 const project=structuredClone(useStore.getState().project);
 Object.assign(project,{assets:{},templates:[],entities:[],animationClips:[],items:[],stateMachines:[],itemFitProfiles:[],spriteDocuments:[]});
 const assets=wolfPreviewAssets();
 for(const a of Object.values(assets))a.dataUri='data:image/png;base64,'+readFileSync(resolve('public/asset-packs/chibi-wolves-v1/frames',a.dataUri.split('/').at(-1)!)).toString('base64');
 addChibiWolves(project,assets);project.activeEntityId=wolfEntity('grey','idle').id;
 return project;
}
it('registers all ten actions for each colour with the requested frame timing and compatible native clips',()=>{
 expect(WOLF_ACTIONS).toHaveLength(10);expect(manifest.animations).toHaveLength(30);
 const p=nativeProject();ProjectSchema.parse(p);
 for(const color of WOLF_COLORS){
  const t=p.templates.find(t=>t.id===wolfTemplate(color).id)!;
  const clips=getClipsForTemplate(t,p.animationClips);expect(clips).toHaveLength(10);
  for(const action of extra){
   const a=manifest.animations.find(a=>a.color===color&&a.action===action)!;
   expect(a.frameWidth).toBe(512);expect(a.frameHeight).toBe(384);expect(a.pivot).toEqual([256,336]);expect(a.pixelsPerMetre).toBe(192);expect(a.frames).toBe(8);
   expect(a.fps).toBe(({idle:6,walk:8,hurt:16,eat:6} as Record<string,number>)[action]);expect(a.loop).toBe(action!=='hurt');
   const clip=clips.find(c=>c.id.endsWith('__'+action))!;expect(exportFramePlan(wolfEntity(color,action),t,clips,[clip.id])).toHaveLength(8);
   for(const file of Object.values(a.directions)){
    const bytes=readFileSync(resolve('public/asset-packs/chibi-wolves-v1',file));expect(bytes.readUInt32BE(16)).toBe(4096);expect(bytes.readUInt32BE(20)).toBe(384);
   }
  }
 }
});
it('evaluates every painted cel, wraps loops, holds single-shot endings, and mirrors only once',()=>{
 const p=nativeProject(),resources={assets:p.assets!,documents:[]};setVisualResources(resources);
 for(const color of WOLF_COLORS)for(const action of WOLF_ACTIONS){
  const t=wolfTemplate(color),c=wolfClips(color).find(c=>c.id.endsWith('__'+action))!;
  const render=(ms:number,view:'right'|'left'='right')=>evaluateExportScene(wolfEntity(color,action,view),t,p.animationClips,[],[],{key:'test',clip:c,frame:0,timeMs:ms},undefined,resources);
  for(let i=0;i<8;i++){
   const r=render(i*1000/c.fps+.01),l=render(i*1000/c.fps+.01,'left');
   expect(r.visuals).toHaveLength(1);expect(r.visuals[0].content).toEqual({kind:'raster',assetId:wolfFrameId(color,action,i)});
   expect(l.visuals[0].content).toEqual(r.visuals[0].content);
   expect(r.visuals[0].worldMatrix[0]).toBe(1);expect(l.visuals[0].worldMatrix[0]).toBe(-1);
  }
  expect(render(c.durationMs+1).visuals[0].content).toEqual({kind:'raster',assetId:wolfFrameId(color,action,c.loops?0:7)});
 }
});
it('adds missing actions to previously authored wolves without overwriting fitting or manual clips',()=>{
 const p=nativeProject(),t=p.templates[0],e=p.entities[0];
 t.boneParts![0].localX=13;t.boneParts![0].attachments!.idle_0={kind:'raster',assetId:'manual'};e.name='Мой волк';p.animationClips[0].label='Мой клип';
 const removed=p.animationClips.find(c=>c.id==='chibi_wolf_grey__hurt')!;p.animationClips=p.animationClips.filter(c=>c.id!==removed.id);delete t.boneParts![0].attachments!.hurt_3;
 const before=p.entities.length;addChibiWolves(p,wolfPreviewAssets());
 expect(p.entities).toHaveLength(before);expect(p.templates).toHaveLength(3);expect(p.animationClips).toHaveLength(30);
 expect(t.boneParts![0].localX).toBe(13);expect(t.boneParts![0].attachments!.idle_0).toEqual({kind:'raster',assetId:'manual'});expect(t.boneParts![0].attachments!.hurt_3).toBeTruthy();expect(e.name).toBe('Мой волк');expect(p.animationClips[0].label).toBe('Мой клип');
});

it.skipIf(!process.env.WOLF_REVIEW)('exports the native project, both-facing normal-art sheets and animated ground preview',()=>{
 const out=resolve(process.env.WOLF_REVIEW!),p=nativeProject();mkdirSync(out,{recursive:true});
 p.name='THE END · Волки · все 10 движений';
 const assets=p.assets!;
 function add(id:string,file:string){const bytes=readFileSync(file);assets[id]={id,name:id,mimeType:'image/png',width:bytes.readUInt32BE(16),height:bytes.readUInt32BE(20),dataUri:'data:image/png;base64,'+bytes.toString('base64')};}
 add('wolf_meadow','D:/TheEnd/engine/assets/planetki/terrain/base/meadow.png');
 const ground=`<defs><pattern id="meadow" width="64" height="64" patternUnits="userSpaceOnUse"><image href="${assets.wolf_meadow.dataUri}" width="64" height="64"/></pattern></defs><rect width="100%" height="100%" fill="url(#meadow)"/>`;
 for(const t of p.templates){
  t.bones.push({id:'review_ground',name:'Луг · только примерка',parentId:null,length:0,restPose:{tx:0,ty:0,rotation:0,scaleX:1,scaleY:1}});
  t.boneParts!.push({id:'review_ground',boneId:'review_ground',naturalWidth:640,naturalHeight:640,localX:0,localY:0,zOffset:-1000,content:{kind:'vector',svgData:`<svg xmlns="http://www.w3.org/2000/svg" width="640" height="640">${ground}</svg>`}});
 }
 const tt=tokenTemplate(1),chibi=tokenEntity('Чиби · сравнение масштаба',1,{token_hair:'hair_0',token_torso:'clothes_1',token_eyes:'eyes_fantasy_2',token_brows:'brows_extra_0',token_nose:'face_9',token_mouth:'mouth_male_thin'});
 p.templates.push(tt);p.entities.push(chibi);p.items=tokenItems().filter(i=>chibi.slots.some(s=>s.itemId===i.id));p.animationClips.push(...tokenClips(tt.id));
 const needed=JSON.stringify([tt,p.items]),tokens=tokenPreviewAssets();
 for(const a of Object.values(tokens))if(needed.includes(JSON.stringify(a.id))){a.dataUri='data:image/png;base64,'+readFileSync(resolve('public/asset-packs/chibi-tokens-v1',a.dataUri.split('/').at(-1)!)).toString('base64');assets[a.id]=a;}
 ProjectSchema.parse(p);writeFileSync(resolve(out,'asset-composer-project.json'),JSON.stringify(p));
 const resources={assets,documents:[]};setVisualResources(resources);
 const camera={x:-133.3333333333,y:-178,size:266.6666666667};
 const scene=(color:typeof WOLF_COLORS[number],action:string,timeMs:number,view:'right'|'left'='right')=>{
  const c=wolfClips(color).find(c=>c.id.endsWith('__'+action))!;
  return evaluateExportScene(wolfEntity(color,action,view),wolfTemplate(color),p.animationClips,[],[],{key:'review',clip:c,frame:timeMs*c.fps/1000,timeMs},undefined,resources);
 };
 const report:any={frameSize:[512,384],pivot:[256,336],pixelsPerMetre:192,actions:[],reviewKind:'full-painted-cel normal-art review; no segmented limb rig'};
 for(const color of WOLF_COLORS)for(const action of extra){
  const clip=wolfClips(color).find(c=>c.id.endsWith('__'+action))!;
  let xray='';try{buildAnimationReview({entity:wolfEntity(color,action),template:wolfTemplate(color),clips:p.animationClips,clip,items:[]});}catch(error){xray=String(error);}
  expect(xray).toContain(XRAY_UNSUPPORTED);
  const diagnostics:any={color,action,xray:{supported:false,reason:XRAY_UNSUPPORTED},frames:[]};
  for(const view of ['right','left'] as const){
   const reg=createSvgAssetRegistry(color+action+view);let art='';
   for(let i=0;i<8;i++){
    const s=scene(color,action,i*1000/clip.fps+.01,view);
    art+=`<g transform="translate(${i%4*256} ${Math.floor(i/4)*256})">${composeFrameSvg(s,camera,256,reg)}<text x="8" y="248" fill="white" font-size="13">${i+1} · ${Math.round(i*1000/clip.fps)} мс · ${view}</text></g>`;
    diagnostics.frames.push({view,index:i,timeMs:i*1000/clip.fps,visuals:s.visuals.map(v=>({id:v.id,content:v.content,matrix:v.worldMatrix,bounds:v.worldBounds}))});
   }
   writeFileSync(resolve(out,`wolf_${color}_${action}-${view}-review.png`),new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="1024" height="512">${reg.definitions()}${ground}${art}</svg>`).render().asPng());
  }
  writeFileSync(resolve(out,`wolf_${color}_${action}-review.json`),JSON.stringify(diagnostics,null,2));report.actions.push({color,action,fps:clip.fps,loops:clip.loops,xray:'not applicable to full-cel sprite'});
 }
 const motion=resolve(out,'motion');mkdirSync(motion,{recursive:true});
 for(let frame=0;frame<48;frame++){
  const reg=createSvgAssetRegistry('wolf-motion-'+frame);let art='';
  for(const [row,action] of extra.entries())for(const [col,color] of WOLF_COLORS.entries()){
   art+=`<g transform="translate(${col*320} ${row*260})">${composeFrameSvg(scene(color,action,frame*1000/24),camera,260,reg)}<text x="8" y="250" fill="white" font-size="15">${color} · ${WOLF_ACTION_LABELS[action]}</text></g>`;
  }
  writeFileSync(resolve(motion,String(frame).padStart(3,'0')+'.png'),new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="960" height="1040">${reg.definitions()}${ground}${art}</svg>`).render().asPng());
 }
 const reg=createSvgAssetRegistry('wolf-size-comparison');let art='';
 for(const [row,color] of WOLF_COLORS.entries())for(const [col,action] of ['guard','idle','walk','run','hurt','eat'].entries())art+=`<g transform="translate(${col*240} ${row*260})">${composeFrameSvg(scene(color,action,0),camera,240,reg)}<text x="8" y="254" fill="white" font-size="13">${color} · ${action}</text></g>`;
 const cs=evaluateExportScene(chibi,tt,p.animationClips,p.items,[],{key:'chibi',clip:null,frame:0,timeMs:0},undefined,resources);
 art+=`<g transform="translate(0 780)">${composeFrameSvg(cs,{...camera,y:-240},240,reg)}<text x="8" y="254" fill="white" font-size="13">Чиби · тот же масштаб</text></g>`;
 writeFileSync(resolve(out,'scale-comparison.png'),new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="1440" height="1040">${reg.definitions()}${ground}${art}</svg>`).render().asPng());
 report.manifestSha256=createHash('sha256').update(readFileSync('public/asset-packs/chibi-wolves-v1/manifest.json')).digest('hex');
 writeFileSync(resolve(out,'validation.json'),JSON.stringify(report,null,2));
},900000);
