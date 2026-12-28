// @vitest-environment jsdom
import {it, expect} from 'vitest';
import {readFileSync, writeFileSync, mkdirSync} from 'node:fs';
import {resolve} from 'node:path';
import {Resvg} from '@resvg/resvg-js';
import {tokenTemplate,tokenClips,tokenEntity,tokenItems,tokenPreviewAssets} from '../src/data/chibiTokenPack';
import {SEATED_TOKEN_ACTIONS} from '../src/data/chibiSeatedPalms';
import {evaluateExportScene, composeFrameSvg} from '../src/lib/exportFrames';
import {setVisualResources} from '../src/lib/visualContent';
import {createSvgAssetRegistry} from '../src/lib/visualRenderer';
import {ProjectSchema} from '../src/domain/schema';
import {useStore} from '../src/store';
import {buildRigAnimations} from '../src/lib/theEndRigPack';

const ages=['adult','teen','child','elder'] as const;
it.skipIf(!process.env.SEATED_RIG_EXPORT)('exports poses into the existing rig without rebuilding or dropping any looks',()=>{
 const folders=['public/asset-packs/chibi-rig-v1','D:/TheEnd/engine/worlds/materik/asset-packs/chibi-rig-v1'];
 for(const folder of folders){
  const before=readFileSync(resolve(folder,'manifest.json'),'utf8');
  for(const age of ages)writeFileSync(resolve(folder,'animations-'+age+'.json'),JSON.stringify(buildRigAnimations(age)));
  expect(readFileSync(resolve(folder,'manifest.json'),'utf8')).toBe(before);
 }
});
it('joins sitting to rest, keeps head size, empty hands and seamless rest for every age and profile',()=>{
 const t=tokenTemplate(1),clips=tokenClips(t.id,true),items=tokenItems();
 const sit=clips.find(c=>c.name==='sit')!,rest=clips.find(c=>c.name==='rest')!;
 expect(sit.durationMs).toBe(700);expect(sit.loops).toBe(false);expect(rest.loops).toBe(true);
 for(const age of ages)for(const view of ['right','left'] as const){
  const e=tokenEntity('Посадка',1,{token_torso:'clothes_5',token_headgear:'helmets_0',token_main:'weapons_2',token_off:'weapons_6'},'sit',{},'male',age);e.appearance!.view=view;
  const scene=(c:typeof sit,timeMs:number)=>{e.activeAnimationClipId=c.id;return evaluateExportScene(e,t,clips,items,[],{key:'seat',clip:c,frame:timeMs*c.fps/1000,timeMs});};
  const end=scene(sit,700),start=scene(rest,0),loop=scene(rest,2800);
  for(const id of ['root','chest','head','token_palm_main','token_palm_off']){
   expect(start.skeleton.bones.get(id)).toEqual(end.skeleton.bones.get(id));
   expect(loop.skeleton.bones.get(id)).toEqual(start.skeleton.bones.get(id));
  }
  const head=(s:ReturnType<typeof scene>)=>s.skeleton.bones.get('head')!;
  const scale=(s:ReturnType<typeof scene>)=>{const b=head(s);return [b.scaleX,b.scaleY];};
  expect(scale(scene(sit,0))).toEqual(scale(end));
  for(const name of SEATED_TOKEN_ACTIONS){const c=clips.find(c=>c.name===name)!,s=scene(c,c.durationMs*.4);expect(s.visuals.filter(v=>v.id.startsWith('part__token_palm_'))).toHaveLength(2);expect(s.visuals.some(v=>['token_main','token_off','token_support','token_projectile'].includes(v.slotId??''))).toBe(false);}
 }
});

it.skipIf(!process.env.SEATED_REVIEW)('exports native bench fitting for all ages, clothes and both directions',()=>{
 const oldHands=!!process.env.SEATED_EXISTING_HANDS;
 const out='D:/TheEnd/engine/art-reviews/'+(oldHands?'chibi-seated-existing-hands':'chibi-seated');mkdirSync(out,{recursive:true});
 const p=structuredClone(useStore.getState().project);Object.assign(p,{name:'THE END · Посадка на скамью · четыре возраста',assets:tokenPreviewAssets(),templates:[],entities:[],animationClips:[],items:tokenItems(),stateMachines:[],spriteDocuments:[]});
 for(const a of Object.values(p.assets!))a.dataUri='data:image/png;base64,'+readFileSync(resolve('public/asset-packs/chibi-tokens-v1',a.dataUri.split('/').at(-1)!)).toString('base64');
 if(oldHands)for(const palette of ['warm','light','dark','olive','leather','steel'])p.assets!['token_atlas_seated_palm_'+palette].dataUri='data:image/png;base64,'+readFileSync(resolve('public/asset-packs/chibi-hands-v1','relaxed_'+palette+'_right.png')).toString('base64');
 const bytes=readFileSync('D:/TheEnd/engine/assets/fantasy-village-v1/carved_bench.png');p.assets!.review_bench={id:'review_bench',name:'Резная скамья',mimeType:'image/png',width:1536,height:1024,dataUri:'data:image/png;base64,'+bytes.toString('base64')};
 const t=tokenTemplate(1);t.bones.push({id:'review_bench',name:'Скамья',parentId:null,length:0,restPose:{tx:0,ty:0,rotation:0,scaleX:1,scaleY:1}});t.boneParts!.push({id:'review_bench',boneId:'review_bench',content:{kind:'raster',assetId:'review_bench'},naturalWidth:300,naturalHeight:200,localX:0,localY:0,zOffset:-1000});p.templates.push(t);p.animationClips=tokenClips(t.id);
 const resources={assets:p.assets!,documents:[]};setVisualResources(resources);
 for(const age of ages)for(const heavy of [false,true])for(const view of ['right','left'] as const){
  const e=tokenEntity(`${age} · ${heavy?'латы':'одежда'} · ${view}`,1,{token_hair:'hair_0',token_torso:heavy?'clothes_5':'clothes_0',token_headgear:heavy?'helmets_0':'',token_eyes:'face_0',token_mouth:'mouth_male_thin'},'sit',{},'male',age);e.appearance!.view=view;p.entities.push(e);
  const reg=createSvgAssetRegistry(age+heavy+view);let art='';
  for(const [i,[name,fraction]] of (['sit','rest'].flatMap(n=>[0,.2,.38,.52,.72,1].map(f=>[n,f] as const))).entries()){
   const c=p.animationClips.find(c=>c.name===name)!;e.activeAnimationClipId=c.id;
   const s=evaluateExportScene(e,t,p.animationClips,p.items,[],{key:'bench',clip:c,frame:0,timeMs:c.durationMs*fraction},undefined,resources);
   art+=`<g transform="translate(${i%6*256} ${Math.floor(i/6)*320})">${composeFrameSvg(s,{x:-180,y:-250,size:360},256,reg)}<text x="8" y="300" fill="white" font-size="14">${name} ${Math.round(fraction*100)}%</text></g>`;
  }
  writeFileSync(resolve(out,age+'-'+(heavy?'heavy':'cloth')+'-'+view+'.png'),new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="1536" height="640"><rect width="100%" height="100%" fill="#344037"/>${reg.definitions()}${art}</svg>`).render().asPng());e.activeAnimationClipId=t.id+'__sit';
 }
 p.activeEntityId=p.entities[0].id;ProjectSchema.parse(p);writeFileSync(resolve(out,'asset-composer-project.json'),JSON.stringify(p));
},900000);
