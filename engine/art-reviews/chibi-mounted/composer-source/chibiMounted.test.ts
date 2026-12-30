// @vitest-environment jsdom
import {beforeAll,describe,expect,it} from 'vitest';
import {readFileSync,writeFileSync,mkdirSync} from 'node:fs';
import {resolve} from 'node:path';
import {Resvg} from '@resvg/resvg-js';
import {MOUNTED_ACTIONS,mountedActionsFor,mountedTemplate,mountedClips,mountedEntity,mountedAssets,mountedRegistration,mountedResponse,addMountedRiders} from '../src/data/chibiMounted';
import {CHIBI_HORSES} from '../src/data/chibiHorses';
import {tokenItems} from '../src/data/chibiTokenPack';
import {evaluateExportScene,composeFrameSvg,exportCamera} from '../src/lib/exportFrames';
import {buildAnimationReview} from '../src/lib/animationReview';
import {createSvgAssetRegistry} from '../src/lib/visualRenderer';
import {setVisualResources} from '../src/lib/visualContent';
import {ProjectSchema} from '../src/domain/schema';
import {useStore} from '../src/store';

const template=mountedTemplate(),clips=mountedClips(),items=tokenItems(),assets=mountedAssets();
beforeAll(()=>{
 for(const a of Object.values(assets)){
  const path=a.dataUri.slice(a.dataUri.indexOf('asset-packs/'));
  a.dataUri='data:image/png;base64,'+readFileSync(resolve('public',path)).toString('base64');
 }
 setVisualResources({assets,documents:[]});
});
const scene=(id:string,timeMs:number,view:'right'|'left'='right')=>{
 const entity=mountedEntity(id,1,view),clip=clips.find(c=>c.id===entity.activeAnimationClipId)!;
 return evaluateExportScene(entity,template,clips,items,[],{key:'mounted',clip,frame:timeMs*clip.fps/1000,timeMs});
};
describe('mounted rider',()=>{
 it('respects every breed PPM and only offers existing locomotion; retains the dune kneel',()=>{
  expect(CHIBI_HORSES.species.length).toBe(16);
  for(const species of CHIBI_HORSES.species){
   const actions=mountedActionsFor(species.id),t=mountedTemplate(1,species.id);
   for(const a of actions){
    expect(species.actions).toContain(a.horse);
    const r=mountedRegistration(a,0,species.id),raw=CHIBI_HORSES.animations.find(m=>m.beast===species.id&&m.action===a.horse)!;
    expect(r.saddle[1]).toBeCloseTo((raw.registration![0].saddle![1]-336)*100/species.pixelsPerMetre,8);
   }
   expect(t.boneParts![0].naturalWidth).toBeCloseTo(512*100/species.pixelsPerMetre,8);
   expect(actions.some(a=>a.id==='jump')).toBe(species.actions.includes('jump'));
  }
  expect(mountedActionsFor('horse_dune').some(a=>a.id==='kneel')).toBe(true);
 });
 it('uses the exact horse frame seat once; preserves an independent head and torso on every sampled phase',()=>{
  for(const a of MOUNTED_ACTIONS){
   const c=clips.find(c=>c.id===mountedEntity(a.id).activeAnimationClipId)!;
   for(const view of ['right','left'] as const)for(let i=0;i<Math.ceil(c.durationMs*24/1000);i++){
    const time=i*1000/24;
    const s=scene(a.id,time,view),seat=s.skeleton.bones.get('mount_seat')!,r=mountedRegistration(a,time);
    expect(seat.x,a.id+' '+view+' '+time).toBeCloseTo(r.saddle[0]*(view==='left'?-1:1),6);expect(seat.y,a.id+' '+view+' '+time).toBeCloseTo(r.saddle[1],6);
    for(const v of s.visuals)expect(v.worldMatrix.every(Number.isFinite),a.id+' '+v.id).toBe(true);
    expect(s.visuals.some(v=>v.id==='part__mounted_horse')).toBe(true);
    expect(Math.abs(s.skeleton.bones.get('root')!.y-seat.y)).toBeLessThan(26);
   }
  }
 });
 it('folds forward in flight, absorbs landing, and keeps head scale independent from the response',()=>{
  const a=MOUNTED_ACTIONS.find(a=>a.id==='jump')!,d=mountedRegistration(a,0).duration;
  expect(mountedResponse(a,d*.38).lean).toBeGreaterThan(32);
  expect(mountedResponse(a,d*.38).lift).toBeLessThan(-10);
  expect(mountedResponse(a,d*.70).lift).toBeGreaterThan(0);
  const hs=[0,.22,.38,.50,.70,1].map(f=>scene('jump',d*f).skeleton.bones.get('head')!);
  expect(new Set(hs.map(h=>h.rotation.toFixed(2))).size).toBeGreaterThan(4);
  for(const h of hs){expect(h.scaleX).toBe(1);expect(h.scaleY).toBe(1);}
  const run=MOUNTED_ACTIONS.find(a=>a.id==='run')!,rd=mountedRegistration(run,0).duration;
  for(const key of ['lean','head','lift','slide'] as const)expect(mountedResponse(run,0)[key]).toBeCloseTo(mountedResponse(run,rd)[key],10);
 });
 it('keeps combat distinct, preserves bow string motion and does not invent limbs for the token',()=>{
  const signatures=new Set(MOUNTED_ACTIONS.filter(a=>a.grips).map(a=>JSON.stringify(a.grips)));
  expect(signatures.size).toBe(MOUNTED_ACTIONS.filter(a=>a.grips).length);
  const bow=clips.find(c=>c.name==='longbow_shoot')!;
  expect(bow.layers.flatMap(l=>l.tracks).some(t=>t.boneId==='token_draw')).toBe(true);
  expect(scene('bow',bow.durationMs*.58).skeleton.bones.get('mount_rein_hand')!.scaleX).toBe(0);
  expect(template.bones.some(b=>b.id==='knee_l')).toBe(false);
 });
 it('round-trips the native project and adds without duplicates or replacing authored definitions',()=>{
  const p=structuredClone(useStore.getState().project);addMountedRiders(p,assets);
  const owned=p.templates.find(t=>t.id===template.id)!;owned.description='Авторская правка';
  const counts=[p.templates.length,p.entities.length,p.animationClips.length,p.items.length];addMountedRiders(p,assets);
  expect([p.templates.length,p.entities.length,p.animationClips.length,p.items.length]).toEqual(counts);
  expect(p.templates.find(t=>t.id===template.id)!.description).toBe('Авторская правка');
  expect(ProjectSchema.parse(JSON.parse(JSON.stringify(p))).templates.some(t=>t.id===template.id)).toBe(true);
 });
});

it.skipIf(!process.env.MOUNTED_REVIEW)('exports the native project, both directions, X-Ray sheets and moving art review',()=>{
 const out=resolve(process.env.MOUNTED_REVIEW!);mkdirSync(out,{recursive:true});
 for(const a of Object.values(assets)){
  if(a.dataUri.startsWith('data:'))continue;
  const path=a.dataUri.slice(a.dataUri.indexOf('asset-packs/'));
  a.dataUri='data:image/png;base64,'+readFileSync(resolve('public',path)).toString('base64');
 }
 setVisualResources({assets,documents:[]});
 const p=structuredClone(useStore.getState().project);
 Object.assign(p,{id:'mounted-rider-art',name:'THE END · Всадник и верховой бой',templates:[template],entities:MOUNTED_ACTIONS.map(a=>mountedEntity(a.id)),animationClips:clips,items,assets,stateMachines:[],spriteDocuments:[]});
 p.activeEntityId=mountedEntity('run').id;ProjectSchema.parse(p);writeFileSync(resolve(out,'asset-composer-project.json'),JSON.stringify(p));
 if(process.env.MOUNTED_REVIEW_VARIANTS){
  const dir=resolve(out,'variants');mkdirSync(dir,{recursive:true});
  for(const species of CHIBI_HORSES.species){
   const va=mountedAssets(species.id),ve=mountedEntity('run',1,'right',species.id),vt=mountedTemplate(1,species.id),vc=mountedClips(1,species.id),clip=vc.find(c=>c.id===ve.activeAnimationClipId)!;
   const time=clip.durationMs*.5,a=mountedActionsFor(species.id).find(a=>a.id==='run')!,frame=mountedRegistration(a,time,species.id).index;
   for(const [id,value] of Object.entries(va)){
    if(assets[id]?.dataUri.startsWith('data:'))value.dataUri=assets[id].dataUri;
    else if(id===`${species.id}_run_${frame}`)value.dataUri='data:image/png;base64,'+readFileSync(resolve('public',value.dataUri.slice(value.dataUri.indexOf('asset-packs/')))).toString('base64');
   }
   setVisualResources({assets:va,documents:[]});
   const s=evaluateExportScene(ve,vt,vc,items,[],{key:'breed',clip,frame:time*clip.fps/1000,timeMs:time}),reg=createSvgAssetRegistry(species.id);
   const art=composeFrameSvg(s,exportCamera([s],.12),512,reg);
   const svg=`<svg xmlns="http://www.w3.org/2000/svg" width="512" height="512"><rect width="100%" height="100%" fill="#344037"/>${reg.definitions()}${art}</svg>`;
   writeFileSync(resolve(dir,species.id+'.png'),new Resvg(svg,{font:{loadSystemFonts:false}}).render().asPng());
  }
  setVisualResources({assets,documents:[]});
 }
 const summary=[];
 const wanted=process.env.MOUNTED_REVIEW_ACTIONS?.split(',');
 for(const a of MOUNTED_ACTIONS.filter(a=>!wanted||wanted.includes(a.id))){
  const e=mountedEntity(a.id),c=clips.find(c=>c.id===e.activeAnimationClipId)!;
  const review=buildAnimationReview({entity:e,template,clips,clip:c,items,options:{mode:'rig',depthShading:true,markers:true,showEquipment:true}});
  const dir=resolve(out,'review',a.id);mkdirSync(dir,{recursive:true});
  for(const sheet of review.sheets){
   writeFileSync(resolve(dir,'xray-'+sheet.facing+'.svg'),sheet.svg);
   writeFileSync(resolve(dir,'xray-'+sheet.facing+'.png'),new Resvg(sheet.svg,{font:{loadSystemFonts:false,fontFiles:['C:/Windows/Fonts/arial.ttf'],defaultFontFamily:'Arial'}}).render().asPng());
  }
  writeFileSync(resolve(dir,'diagnostics.json'),JSON.stringify(review.report,null,2));
  const fps=12,count=Math.ceil(c.durationMs*fps/1000);
  const scenes=(['right','left'] as const).flatMap(view=>Array.from({length:count},(_,i)=>scene(a.id,i*1000/fps,view)));
  const camera=exportCamera(scenes,.13);
  for(const view of ['right','left'] as const){
   const frames=resolve(out,'frames',a.id,view);mkdirSync(frames,{recursive:true});
   for(let i=0;i<count;i++){
    const s=scene(a.id,i*1000/fps,view),reg=createSvgAssetRegistry(a.id+view+i);
    const frame=composeFrameSvg(s,camera,512,reg);
    const svg=`<svg xmlns="http://www.w3.org/2000/svg" width="512" height="512"><rect width="100%" height="100%" fill="#344037"/>${reg.definitions()}${frame}</svg>`;
    writeFileSync(resolve(frames,String(i).padStart(3,'0')+'.png'),new Resvg(svg,{font:{loadSystemFonts:false}}).render().asPng());
   }
  }
  summary.push({id:a.id,label:a.label,clipId:c.id,horse:a.horse,weapon:a.weapon??null,off:a.off??null,durationMs:c.durationMs,nativeFps:c.fps,previewFps:fps,previewFrames:count,loop:c.loops,camera,review:'review/'+a.id,warningCount:review.report.warnings.length});
  console.log('REVIEW',a.id,count,'frames x2');
 }
 const before=wanted?JSON.parse(readFileSync(resolve(out,'manifest.json'),'utf8')).actions:[];
 const merged=MOUNTED_ACTIONS.map(a=>summary.find(s=>s.id===a.id)??before.find((s:{id:string})=>s.id===a.id)).filter(Boolean);
 writeFileSync(resolve(out,'manifest.json'),JSON.stringify({status:'artist-review-not-game-integration',actions:merged},null,2));
},900000);
