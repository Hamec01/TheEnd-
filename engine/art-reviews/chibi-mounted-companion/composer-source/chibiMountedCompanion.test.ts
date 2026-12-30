// @vitest-environment jsdom
import {beforeAll,expect,it} from 'vitest';
import {readFileSync,writeFileSync,mkdirSync} from 'node:fs';
import {resolve} from 'node:path';
import {Resvg} from '@resvg/resvg-js';
import {companionTemplate,companionClips,companionEntity,companionActions,addMountedCompanion,supportsMountedCompanion} from '../src/data/chibiMountedCompanion';
import {mountedAssets,mountedRegistration} from '../src/data/chibiMounted';
import {tokenItems} from '../src/data/chibiTokenPack';
import {evaluateExportScene,exportCamera,composeFrameSvg} from '../src/lib/exportFrames';
import {setVisualResources} from '../src/lib/visualContent';
import {createSvgAssetRegistry} from '../src/lib/visualRenderer';
import {ProjectSchema} from '../src/domain/schema';
import {useStore} from '../src/store';

const t=companionTemplate(),cs=companionClips(),items=tokenItems(),assets=mountedAssets();
beforeAll(()=>{
 for(const a of Object.values(assets)){
  const f=a.dataUri.slice(a.dataUri.indexOf('asset-packs/'));
  a.dataUri='data:image/png;base64,'+readFileSync(resolve('public',f)).toString('base64');
 }
 setVisualResources({assets,documents:[]});
});
const scene=(action:string,timeMs:number,view:'right'|'left'='right')=>{
 const e=companionEntity(action,view),c=cs.find(c=>c.id===e.activeAnimationClipId)!;
 return evaluateExportScene(e,t,cs,items,[],{key:action,clip:c,frame:timeMs*c.fps/1000,timeMs});
};
it('keeps both seats tied to the same horse frame, heads distinct and hold fixed in both directions',()=>{
 for(const action of companionActions())for(const view of ['right','left'] as const){
  const c=cs.find(c=>c.id.endsWith('__'+action.id))!;
  for(let i=0;i<8;i++){
   const time=i*c.durationMs/8,s=scene(action.id,time,view),b=s.skeleton.bones;
   expect(b.get('mount_seat')!.y).toBeCloseTo(mountedRegistration(action,time).saddle[1],5);
   const head=b.get('head')!,other=b.get('passenger_head')!;
   const headDistance=Math.hypot(head.x-other.x,head.y-other.y);
   expect(headDistance).toBeGreaterThan(24);expect(headDistance).toBeLessThan(48);
   expect(other.scaleX).toBeCloseTo(head.scaleX,5);expect(other.scaleY).toBeCloseTo(head.scaleY,5);
   for(const v of s.visuals)expect(v.worldMatrix.every(Number.isFinite),action.id+' '+v.id).toBe(true);
   expect(s.visuals.some(v=>v.id==='part__passenger_token_head')).toBe(true);
   const root=b.get('root')!,hold=b.get('passenger_hold_near')!;
   const passenger=b.get('passenger_root')!;
   expect(Math.hypot(root.x-passenger.x,root.y-passenger.y)).toBeCloseTo(Math.hypot(24,6),5);
   expect(Math.hypot(root.x-hold.x,root.y-hold.y)).toBeCloseTo(Math.hypot(9,25),5);
  }
 }
});
it('offers a passenger only when a horse has frame-by-frame rider sockets',()=>{
 expect(supportsMountedCompanion('horse_common_bay_tack')).toBe(true);
 expect(supportsMountedCompanion('foal_bay')).toBe(false);
});
it('round trips and preserves an authored passenger when adding again',()=>{
 const p=structuredClone(useStore.getState().project);addMountedCompanion(p,assets);
 p.templates.find(x=>x.id===t.id)!.description='Посадка автора';
 const counts=[p.templates.length,p.entities.length,p.animationClips.length];
 addMountedCompanion(p,assets);
 expect([p.templates.length,p.entities.length,p.animationClips.length]).toEqual(counts);
 expect(ProjectSchema.parse(p).templates.find(x=>x.id===t.id)!.description).toBe('Посадка автора');
});
it.skipIf(!process.env.COMPANION_REVIEW)('exports the editable project and animations with one stable camera',()=>{
 const out=resolve(process.env.COMPANION_REVIEW!);mkdirSync(out,{recursive:true});
 const p=structuredClone(useStore.getState().project);
 Object.assign(p,{id:'mounted-companion',name:'THE END · Напарник за героем',templates:[t],entities:companionActions().map(a=>companionEntity(a.id)),animationClips:cs,items,assets,stateMachines:[],spriteDocuments:[]});
 p.activeEntityId=companionEntity('run').id;ProjectSchema.parse(p);
 writeFileSync(resolve(out,'asset-composer-project.json'),JSON.stringify(p));
 const wanted=process.env.COMPANION_ACTIONS?.split(','),manifest=[];
 for(const a of companionActions().filter(a=>!wanted||wanted.includes(a.id))){
  const c=cs.find(c=>c.id.endsWith('__'+a.id))!,fps=12,count=Math.ceil(c.durationMs*fps/1000);
  const all=(['right','left'] as const).flatMap(view=>Array.from({length:count},(_,i)=>scene(a.id,i*1000/fps,view))),camera=exportCamera(all,.12);
  const reg=createSvgAssetRegistry('companion-'+a.id),groups=[];
  for(const [row,view] of (['right','left'] as const).entries()){
   for(let i=0;i<count;i++){
    const s=scene(a.id,i*1000/fps,view);
    const art=composeFrameSvg(s,camera,640,reg);
    groups.push('<g transform="translate('+i*640+' '+row*640+')">'+art+'</g>');
   }
  }
  const dir=resolve(out,'sheets');mkdirSync(dir,{recursive:true});
  const svg='<svg xmlns="http://www.w3.org/2000/svg" width="'+count*640+'" height="1280">'+reg.definitions()+groups.join('')+'</svg>';
  writeFileSync(resolve(dir,a.id+'.png'),new Resvg(svg).render().asPng());
  manifest.push({id:a.id,label:c.label,durationMs:c.durationMs,nativeFps:c.fps,previewFps:fps,frames:count,loop:c.loops,camera});
 }
 writeFileSync(resolve(out,'manifest.json'),JSON.stringify({status:'composer-authoring',actions:manifest},null,2));
},300000);
