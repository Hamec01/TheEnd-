// @vitest-environment jsdom
import {it,expect} from 'vitest';
import {readFileSync,writeFileSync,mkdirSync,existsSync} from 'node:fs';
import {resolve} from 'node:path';
import {Resvg} from '@resvg/resvg-js';
import {CHIBI_BEASTS,BEAST_ACTION_LABELS,beastPreviewAssets,beastTemplate,beastClips,beastEntity,addChibiBeasts} from '../src/data/chibiBeasts';
import {wolfTemplate,wolfClips,wolfEntity,wolfPreviewAssets} from '../src/data/chibiWolves';
import {tokenEntity,tokenTemplate,tokenClips,tokenItems,tokenPreviewAssets} from '../src/data/chibiTokenPack';
import {useStore} from '../src/store';
import {ProjectSchema} from '../src/domain/schema';
import {getClipsForTemplate} from '../src/lib/animationCompatibility';
import {evaluateExportScene,composeFrameSvg,exportFramePlan} from '../src/lib/exportFrames';
import {setVisualResources} from '../src/lib/visualContent';
import {createSvgAssetRegistry} from '../src/lib/visualRenderer';
import {buildAnimationReview} from '../src/lib/animationReview';
import {XRAY_UNSUPPORTED} from '../src/lib/animationXRay';
import type {Template,Entity,AnimationClip,VisualAsset} from '../src/domain/types';

const engine='D:/TheEnd/engine';
function nativeProject(beast?:string){
 const p=structuredClone(useStore.getState().project);Object.assign(p,{assets:{},templates:[],entities:[],animationClips:[],items:[],stateMachines:[],itemFitProfiles:[],spriteDocuments:[]});
 const assets=beastPreviewAssets(beast);
 for(const a of Object.values(assets))a.dataUri='data:image/png;base64,'+readFileSync(resolve('public/asset-packs/chibi-beasts-v1/frames',a.dataUri.split('/').at(-1)!)).toString('base64');
 addChibiBeasts(p,assets,beast);p.activeEntityId=p.entities[0]?.id;return p;
}
it('keeps native frame timing, stable placement, one mirror and all registered actions selectable',()=>{
 const p=nativeProject(),resources={assets:p.assets!,documents:[]};setVisualResources(resources);ProjectSchema.parse(p);
 for(const species of CHIBI_BEASTS.species){
  const t=beastTemplate(species.id),clips=beastClips(species.id);expect(getClipsForTemplate(t,p.animationClips)).toHaveLength(clips.length);
  for(const c of clips){
   const action=c.id.split('__').at(-1)!,a=CHIBI_BEASTS.animations.find(a=>a.beast===species.id&&a.action===action)!;
   expect(a.pixelsPerMetre).toBe(species.pixelsPerMetre);expect(exportFramePlan(beastEntity(species.id,action),t,clips,[c.id])).toHaveLength(8);
   const render=(i:number,view:'right'|'left'='right')=>evaluateExportScene(beastEntity(species.id,action,view),t,clips,[],[],{key:'test',clip:c,frame:i,timeMs:i*1000/c.fps+.01},undefined,resources);
   for(let i=0;i<8;i++){const r=render(i),l=render(i,'left');expect(r.visuals).toHaveLength(1);expect(r.visuals[0].content).toEqual({kind:'raster',assetId:species.id+'_'+action+'_'+i});expect(l.visuals[0].content).toEqual(r.visuals[0].content);expect(r.visuals[0].worldMatrix[0]).toBe(1);expect(l.visuals[0].worldMatrix[0]).toBe(-1);}
   expect(render(8).visuals[0].content).toEqual({kind:'raster',assetId:species.id+'_'+action+'_'+(c.loops?0:7)});
  }
 }
 const t=p.templates[0];t.boneParts![0].localX=17;const count=p.entities.length;addChibiBeasts(p,beastPreviewAssets());expect(p.entities).toHaveLength(count);expect(t.boneParts![0].localX).toBe(17);
});

it.skipIf(!process.env.BEAST_REVIEW)('exports complete animal, remains and native fitting beside wolf and chibi on meadow',()=>{
 const beast=process.env.BEAST_REVIEW!,out=resolve(engine,'art-reviews',beast);mkdirSync(out,{recursive:true});
 const species=CHIBI_BEASTS.species.find(s=>s.id===beast)!,p=nativeProject(beast),assets=p.assets!;
 expect(beastClips(beast)).toHaveLength(species.actions.length);
 const add=(id:string,file:string)=>{const bytes=readFileSync(file);assets[id]={id,name:id,mimeType:'image/png',width:bytes.readUInt32BE(16),height:bytes.readUInt32BE(20),dataUri:'data:image/png;base64,'+bytes.toString('base64')};};
 add('beast_meadow',resolve(engine,'assets/planetki/terrain/base/meadow.png'));
 const ground=`<defs><pattern id="meadow" width="64" height="64" patternUnits="userSpaceOnUse"><image href="${assets.beast_meadow.dataUri}" width="64" height="64"/></pattern></defs><rect width="100%" height="100%" fill="url(#meadow)"/>`;
 function floor(t:Template){t.bones.push({id:'review_ground',name:'Луг · примерка',parentId:null,length:0,restPose:{tx:0,ty:0,rotation:0,scaleX:1,scaleY:1}});t.boneParts!.push({id:'review_ground',boneId:'review_ground',naturalWidth:640,naturalHeight:640,localX:0,localY:0,zOffset:-1000,content:{kind:'vector',svgData:`<svg xmlns="http://www.w3.org/2000/svg" width="640" height="640">${ground}</svg>`}});}
 for(const t of p.templates)floor(t);
 const wt=wolfTemplate('grey'),we=wolfEntity('grey','guard'),wc=wolfClips('grey').filter(c=>c.id.endsWith('__guard')||c.id.endsWith('__run'));
 const wa=wolfPreviewAssets();for(const a of Object.values(wa).filter(a=>/wolf_grey_(guard|run)_/.test(a.id))){a.dataUri='data:image/png;base64,'+readFileSync(resolve('public/asset-packs/chibi-wolves-v1/frames',a.dataUri.split('/').at(-1)!)).toString('base64');assets[a.id]=a;}
 floor(wt);p.templates.push(wt);p.entities.push(we);p.animationClips.push(...wc);
 const tt=tokenTemplate(1),chibi=tokenEntity('Чиби · сравнение масштаба',1,{token_hair:'hair_0',token_torso:'clothes_1',token_eyes:'eyes_fantasy_2',token_brows:'brows_extra_0',token_nose:'face_9',token_mouth:'mouth_male_thin'});
 floor(tt);p.templates.push(tt);p.entities.push(chibi);p.items=tokenItems().filter(i=>chibi.slots.some(s=>s.itemId===i.id));p.animationClips.push(...tokenClips(tt.id));
 const needed=JSON.stringify([tt,p.items]);for(const a of Object.values(tokenPreviewAssets()))if(needed.includes(JSON.stringify(a.id))){a.dataUri='data:image/png;base64,'+readFileSync(resolve('public/asset-packs/chibi-tokens-v1',a.dataUri.split('/').at(-1)!)).toString('base64');assets[a.id]=a;}
 const remains=JSON.parse(readFileSync(resolve(engine,'assets/remains-v1/manifest.json'),'utf8'));
 for(const id of ['bones_human','bones_wolf',species.bones]){
  if(p.entities.some(e=>e.id===id)||!existsSync(resolve(engine,'assets/remains-v1',id+'.png')))continue;
  add(id,resolve(engine,'assets/remains-v1',id+'.png'));const ppm=remains.assets.find((a:any)=>a.id===id)?.pixelsPerMetre??192,unit=100/ppm;
  const t=structuredClone(beastTemplate(beast));t.id=id;t.name=id;t.boneParts=[{id:'bones',boneId:'root',content:{kind:'raster',assetId:id},naturalWidth:320*unit,naturalHeight:192*unit,localX:0,localY:-56*unit,zOffset:0}];floor(t);
  const e={...beastEntity(beast),id,name:id,templateId:id,activeAnimationClipId:''};p.templates.push(t);p.entities.push(e);
 }
 p.name='THE END · '+species.name+' · полный набор';ProjectSchema.parse(p);writeFileSync(resolve(out,'asset-composer-project.json'),JSON.stringify(p));
 const resources={assets,documents:[]};setVisualResources(resources);
 const unit=100/species.pixelsPerMetre,camera={x:-256*unit,y:-336*unit,size:512*unit};
 const scene=(action:string,timeMs:number,view:'right'|'left'='right')=>{const c=beastClips(beast).find(c=>c.id.endsWith('__'+action))!;return evaluateExportScene(beastEntity(beast,action,view),beastTemplate(beast),p.animationClips,[],[],{key:'review',clip:c,frame:timeMs*c.fps/1000,timeMs},undefined,resources);};
 const report:any={beast,pixelsPerMetre:species.pixelsPerMetre,frameSize:[512,384],pivot:[256,336],actions:[],xray:{supported:false,reason:XRAY_UNSUPPORTED}};
 for(const c of beastClips(beast)){
  const action=c.id.split('__').at(-1)!,diagnostics:any={action,fps:c.fps,loops:c.loops,frames:[]};
  if(['attack','guard','hurt'].includes(action))expect(()=>buildAnimationReview({entity:beastEntity(beast,action),template:beastTemplate(beast),clips:p.animationClips,clip:c,items:[]})).toThrow(XRAY_UNSUPPORTED);
  for(const view of ['right','left'] as const){
   const reg=createSvgAssetRegistry(beast+action+view);let art='';
   for(let i=0;i<8;i++){const s=scene(action,i*1000/c.fps+.01,view);art+=`<g transform="translate(${i%4*256} ${Math.floor(i/4)*256})">${composeFrameSvg(s,camera,256,reg)}<text x="8" y="248" fill="white" font-size="13">${i+1} · ${Math.round(i*1000/c.fps)} мс · ${view}</text></g>`;diagnostics.frames.push({view,index:i,timeMs:i*1000/c.fps,visuals:s.visuals.map(v=>({id:v.id,content:v.content,matrix:v.worldMatrix,bounds:v.worldBounds}))});}
   writeFileSync(resolve(out,action+'-'+view+'-review.png'),new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="1024" height="512">${reg.definitions()}${ground}${art}</svg>`).render().asPng());
  }
  writeFileSync(resolve(out,action+'-review.json'),JSON.stringify(diagnostics,null,2));report.actions.push({action,fps:c.fps,loops:c.loops});
 }
 const comparison=createSvgAssetRegistry(beast+'-size'),subjects=[p.entities[0],we,chibi,...p.entities.filter(e=>e.id.startsWith('bones_'))];let art='';
 for(const [i,e] of subjects.entries()){const t=p.templates.find(t=>t.id===e.templateId)!,c=p.animationClips.find(c=>c.id===e.activeAnimationClipId)??null;const s=evaluateExportScene(e,t,p.animationClips,p.items,[],{key:'size',clip:c,frame:0,timeMs:0},undefined,resources);art+=`<g transform="translate(${i%3*300} ${Math.floor(i/3)*300})">${composeFrameSvg(s,{x:-150,y:-260,size:300},300,comparison)}<text x="8" y="294" fill="white" font-size="14">${e.name}</text></g>`;}
 writeFileSync(resolve(out,'scale-comparison.png'),new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="900" height="${Math.ceil(subjects.length/3)*300}">${comparison.definitions()}${ground}${art}</svg>`).render().asPng());
 const motion=resolve(out,'motion');mkdirSync(motion,{recursive:true});const clips=beastClips(beast),rows=Math.ceil(clips.length/4);
 for(let f=0;f<48;f++){const reg=createSvgAssetRegistry(beast+'-motion-'+f);let art='';for(const [i,c] of clips.entries()){const action=c.id.split('__').at(-1)!;art+=`<g transform="translate(${i%4*256} ${Math.floor(i/4)*256})">${composeFrameSvg(scene(action,f*1000/24),camera,256,reg)}<text x="8" y="248" fill="white" font-size="14">${BEAST_ACTION_LABELS[action]}</text></g>`;}writeFileSync(resolve(motion,String(f).padStart(3,'0')+'.png'),new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="1024" height="${rows*256}">${reg.definitions()}${ground}${art}</svg>`).render().asPng());}
 writeFileSync(resolve(out,'validation.json'),JSON.stringify(report,null,2));
},900000);
