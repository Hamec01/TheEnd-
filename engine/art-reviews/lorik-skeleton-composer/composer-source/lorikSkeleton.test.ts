// @vitest-environment jsdom
import {beforeAll,expect,it} from 'vitest';
import {existsSync,mkdirSync,readFileSync,writeFileSync} from 'node:fs';
import {resolve} from 'node:path';
import {Resvg} from '@resvg/resvg-js';
import {lorikTemplate,lorikClips,lorikAssets,lorikEntity,lorikPose,LORIK_ACTIONS,addLorikSkeleton} from '../src/data/lorikSkeleton';
import {evaluateExportScene,composeFrameSvg} from '../src/lib/exportFrames';
import {buildAnimationReview} from '../src/lib/animationReview';
import {createSvgAssetRegistry} from '../src/lib/visualRenderer';
import {setVisualResources} from '../src/lib/visualContent';
import {ProjectSchema} from '../src/domain/schema';
import {useStore} from '../src/store';
const t=lorikTemplate(),cs=lorikClips(),assets=lorikAssets();
beforeAll(()=>{
 for(const a of Object.values(assets))a.dataUri='data:image/png;base64,'+readFileSync(resolve('public',a.dataUri.slice(a.dataUri.indexOf('asset-packs/')))).toString('base64');
 setVisualResources({assets,documents:[]});
});
const scene=(id:string,timeMs:number,view:'right'|'left')=>{
 const c=cs.find(c=>c.name===id)!;
 return evaluateExportScene(lorikEntity(id,view),t,cs,[],[],{key:id,clip:c,frame:timeMs*c.fps/1000,timeMs});
};
it('retains the right arm after the first rise and neither arm after the second',()=>{
 for(const f of [0,.25,.5,.75,1]){
  let a=lorikPose('skeleton_gather_one_arm',f).transforms;
  expect(a.arm_l.scaleX).toBe(0);expect(a.arm_r.scaleX).toBe(1);
  a=lorikPose('skeleton_gather_no_arms',f).transforms;
  expect(a.arm_l.scaleX).toBe(0);expect(a.arm_r.scaleX).toBe(0);
 }
 expect(lorikPose('skeleton_gather',1).transforms.arm_l.scaleX).toBe(1);
});
it('keeps each detached arm independently attackable and marks its contact frames',()=>{
 for(const side of ['l','r']){
  const id='skeleton_arm_'+side+'_swoop',b='arm_'+side,other='arm_'+(side==='l'?'r':'l');
  for(const f of [0,.25,.5,.75,1]){
   const p=lorikPose(id,f);expect(p.transforms[b].scaleX).toBe(1);expect(p.transforms[other].scaleX).toBe(0);
   expect(p.transforms.head.scaleX).toBe(0);expect(p.transforms.chest.scaleX).toBe(0);
  }
  expect(lorikPose(id,.5).transforms[b].tx).toBeGreaterThan(45);
  expect(lorikPose(id,0).transforms[b]).toEqual(lorikPose(id,1).transforms[b]);
 }
});
it('has stable cycles and holds its final resting pose',()=>{
 for(const a of LORIK_ACTIONS.filter(a=>a[4]))for(const b of Object.keys(lorikPose(a[0],0).transforms)){
  const p=lorikPose(a[0],0).transforms[b],q=lorikPose(a[0],1).transforms[b];
  for(const k of ['tx','ty','rotation','scaleX','scaleY'] as const)expect(p[k],a[0]+' '+b+' '+k).toBeCloseTo(q[k],6);
 }
 expect(lorikPose('skeleton_last',.85)).toEqual(lorikPose('skeleton_last',1));
});
it('exports real editable parts with finite mirrored transforms and preserves authored changes',()=>{
 for(const a of LORIK_ACTIONS)for(const facing of ['right','left'] as const){
  const c=cs.find(c=>c.name===a[0])!;
  for(const f of [0,.35,.5,.8,1]){
   const sample=Math.floor(f*a[2])/a[2],s=scene(a[0],c.durationMs*sample,facing);
   for(const v of s.visuals)expect(v.worldMatrix.every(Number.isFinite),a[0]+' '+v.id).toBe(true);
   const expected=lorikPose(a[0],sample).transforms,sign=facing==='left'?-1:1;
   for(const id of ['chest','head','arm_l','arm_r']){
    const b=s.skeleton.bones.get(id)!;
    expect(b.x,a[0]+' '+id+' x').toBeCloseTo((expected[id].tx+expected.root.tx)*sign,5);
    expect(b.y,a[0]+' '+id+' y').toBeCloseTo(expected[id].ty+expected.root.ty,5);
   }
  }
 }
 const p=structuredClone(useStore.getState().project);addLorikSkeleton(p,assets);
 p.templates.find(x=>x.id===t.id)!.description='Авторская правка';
 const count=p.entities.length;addLorikSkeleton(p,assets);
 expect(p.entities.length).toBe(count);expect(ProjectSchema.parse(p).templates.find(x=>x.id===t.id)!.description).toBe('Авторская правка');
});
it.skipIf(!process.env.LORIK_REVIEW)('exports the native project, transparent strips and shared combat diagnostics',()=>{
 const out=resolve(process.env.LORIK_REVIEW!);mkdirSync(out,{recursive:true});
 const p=structuredClone(useStore.getState().project);
 Object.assign(p,{id:'lorik-skeleton-composer',name:'THE END · Скелет Милесаны · квест Лорика',templates:[t],entities:LORIK_ACTIONS.map(a=>lorikEntity(a[0])),animationClips:cs,items:[],assets,stateMachines:[],spriteDocuments:[]});
 p.activeEntityId=lorikEntity().id;ProjectSchema.parse(p);
 writeFileSync(resolve(out,'asset-composer-project.json'),JSON.stringify(p));
 const wanted=process.env.LORIK_ACTIONS?.split(','),manifest=[];
 for(const a of LORIK_ACTIONS.filter(a=>!wanted||wanted.includes(a[0]))){
  const [id,label,frames,fps,loop]=a,c=cs.find(c=>c.name===id)!,reg=createSvgAssetRegistry('lorik-'+id),groups=[];
  const width=id==='skeleton_quest_phases'?768:512,offsets=[];
  for(const [row,facing] of (['right','left'] as const).entries())for(let i=0;i<frames;i++){
   const s=scene(id,i*1000/fps,facing);
   const camera=id==='skeleton_quest_phases'?{x:facing==='right'?-200:-400,y:-262.5,size:600}:{x:-200,y:-262.5,size:400};
   const frame=composeFrameSvg(s,camera,width,reg);
   groups.push('<g transform="translate('+i*width+' '+row*384+')"><svg width="'+width+'" height="384" overflow="hidden">'+frame+'</svg></g>');
   offsets.push({frame:i,facing,bones:[...s.skeleton.bones].map(([id,b])=>({id,x:b.x,y:b.y,rotation:b.rotation,scaleX:b.scaleX,scaleY:b.scaleY})),visuals:s.visuals.map(v=>({id:v.id,zIndex:v.zIndex,matrix:v.worldMatrix}))});
  }
  const dir=resolve(out,'sheets');mkdirSync(dir,{recursive:true});
  const svg='<svg xmlns="http://www.w3.org/2000/svg" width="'+width*frames+'" height="768">'+reg.definitions()+groups.join('')+'</svg>';
  writeFileSync(resolve(dir,id+'.png'),new Resvg(svg).render().asPng());
  if(/attack|guard|swoop|scatter/.test(id)){
   const reviewDir=resolve(out,'diagnostics',id);mkdirSync(reviewDir,{recursive:true});
   try{
   const review=buildAnimationReview({entity:lorikEntity(id),template:t,clips:cs,clip:c,items:[],options:{mode:'rig',depthShading:true,markers:true,showEquipment:true}});
   for(const sheet of review.sheets){
    writeFileSync(resolve(reviewDir,sheet.facing+'.svg'),sheet.svg);
    writeFileSync(resolve(reviewDir,sheet.facing+'.png'),new Resvg(sheet.svg,{font:{fontFiles:['C:/Windows/Fonts/arial.ttf']}}).render().asPng());
   }
   writeFileSync(resolve(reviewDir,'report.json'),JSON.stringify(review.report,null,2));
   }catch(error){
    if(!(error instanceof Error)||!error.message.includes('requires separate anatomical body parts'))throw error;
    writeFileSync(resolve(reviewDir,'report.json'),JSON.stringify({supported:false,reason:error.message,anatomy:'Painted skull and ribs, whole detached forearms, segmented legs. Shared anatomical X-Ray does not support this custom token. No substituted anatomy.',nativeFrames:offsets},null,2));
   }
  }
  const hitWindows:Record<string,number[][]>={skeleton_attack:[[6,8]],skeleton_attack_arm_club:[[13,15]],skeleton_attack_overhead:[[6,8]],skeleton_attack_scratch:[[3,5]],skeleton_attack_haymaker:[[5,7],[11,13]],skeleton_attack_kick:[[6,8]],skeleton_attack_kick_no_arms:[[6,8]],skeleton_attack_one_arm:[[6,8]],skeleton_arm_l_swoop:[[3,5]],skeleton_arm_r_swoop:[[3,5]]};
  manifest.push({id,label,frames,fps,durationMs:c.durationMs,loop,holdLast:!loop,frameWidth:width,frameHeight:384,pivot:[256,336],pixelsPerMetre:128,nativeClipId:c.id,hitFrames:hitWindows[id]??[],...(id==='skeleton_scatter'?{detach:{anatomicalSide:'left',frame:6}}:id==='skeleton_scatter_one_arm'?{detach:{anatomicalSide:'right',frame:6}}:{}),...(id==='skeleton_quest_phases'?{previewOnly:true,leftPivot:[512,336]}:{})});
  console.log('EXPORTED',id,frames);
 }
 const previous=wanted&&existsSync(resolve(out,'manifest.json'))?JSON.parse(readFileSync(resolve(out,'manifest.json'),'utf8')).animations:[];
 const merged=LORIK_ACTIONS.map(a=>manifest.find(m=>m.id===a[0])??previous.find((m:{id:string})=>m.id===a[0])).filter(Boolean);
 writeFileSync(resolve(out,'manifest.json'),JSON.stringify({schemaVersion:1,id:'lorik-skeleton-v1',status:'composer-authoring',animations:merged},null,2));
},300000);
