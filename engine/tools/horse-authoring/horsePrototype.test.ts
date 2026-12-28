// @vitest-environment jsdom
import {it,expect} from 'vitest';
import {readFileSync,writeFileSync,mkdirSync} from 'node:fs';
import {resolve} from 'node:path';
import {Resvg} from '@resvg/resvg-js';
import {horsePrototypeAssets,horsePrototypeClips,horsePrototypeEntity,horsePrototypeTemplate} from '../src/data/chibiHorsePrototype';
import {evaluateExportScene,composeFrameSvg} from '../src/lib/exportFrames';
import {worldBoneToMatrix} from '../src/lib/matrixUtils';
import {setVisualResources} from '../src/lib/visualContent';
import {createSvgAssetRegistry} from '../src/lib/visualRenderer';
import {ProjectSchema} from '../src/domain/schema';
const out='D:/TheEnd/engine/art-reviews/horse-prototype';

it('keeps real articulated legs fixed in length, a single mirror and closed loop poses',()=>{
 const t=horsePrototypeTemplate(),e=horsePrototypeEntity(),clips=horsePrototypeClips();
 expect(['saddle','pack','bit'].every(id=>t.bones.some(b=>b.id===id))).toBe(true);
 const frame=(c:typeof clips[number],timeMs:number)=>evaluateExportScene(e,t,clips,[],[],{key:'horse',clip:c,timeMs,frame:timeMs*c.fps/1000});
 for(const c of clips){
  const first=frame(c,0),last=frame(c,c.durationMs);
  if(c.loops)for(const id of t.bones.map(b=>b.id))expect(worldBoneToMatrix(last.skeleton.bones.get(id)!)).toEqual(worldBoneToMatrix(first.skeleton.bones.get(id)!));
  for(let i=0;i<32;i++){
   const s=frame(c,c.durationMs*i/32);
   for(const kind of ['front','back'])for(const side of ['l','r']){
    const id=kind+'_leg_'+side,upper=s.skeleton.bones.get(id)!,lower=s.skeleton.bones.get(id+'_lower')!,pastern=s.skeleton.bones.get(id+'_pastern')!;
    expect(Math.hypot(lower.x-upper.x,lower.y-upper.y)).toBeCloseTo(47,6);expect(Math.hypot(pastern.x-lower.x,pastern.y-lower.y)).toBeCloseTo(kind==='front'?40:43,6);
   }
  }
 }
});

it.skipIf(!process.env.HORSE_REVIEW)('exports the segmented horse in native Composer beside a chibi and wolf',()=>{
 mkdirSync(out,{recursive:true});mkdirSync(resolve(out,'motion'),{recursive:true});
 const p=JSON.parse(readFileSync('D:/TheEnd/engine/art-reviews/bear_brown/asset-composer-project.json','utf8'));
 p.name='THE END · Гнедая лошадь · проба из частей';p.entities=p.entities.filter((e:any)=>e.name==='Чиби · сравнение масштаба'||e.id==='chibi_wolf_grey__guard__right');
 p.templates=p.templates.filter((t:any)=>p.entities.some((e:any)=>e.templateId===t.id));p.animationClips=p.animationClips.filter((c:any)=>p.templates.some((t:any)=>t.id===c.templateId));
 const required=JSON.stringify([p.templates,p.items,p.animationClips]);p.assets=Object.fromEntries(Object.entries(p.assets).filter(([id])=>required.includes(JSON.stringify(id))));
 const assets=horsePrototypeAssets();for(const a of Object.values(assets))a.dataUri='data:image/png;base64,'+readFileSync(resolve('public/asset-packs/horse-rig-v1/parts',a.dataUri.split('/').at(-1)!)).toString('base64');Object.assign(p.assets,assets);
 const t=horsePrototypeTemplate(),e=horsePrototypeEntity(),clips=horsePrototypeClips();p.templates.push(t);p.entities.unshift(e);p.animationClips.push(...clips);p.activeEntityId=e.id;
 ProjectSchema.parse(p);writeFileSync(resolve(out,'asset-composer-project.json'),JSON.stringify(p));
 const resources={assets:p.assets,documents:[]};setVisualResources(resources);
 const meadow=readFileSync('D:/TheEnd/engine/assets/planetki/terrain/base/meadow.png').toString('base64');const floor=`<defs><pattern id="meadow" width="64" height="64" patternUnits="userSpaceOnUse"><image href="data:image/png;base64,${meadow}" width="64" height="64"/></pattern></defs><rect width="100%" height="100%" fill="url(#meadow)"/>`;
 const scene=(c:typeof clips[number],ms:number,left=false)=>evaluateExportScene({...e,appearance:{...e.appearance!,view:left?'left':'right'}},t,p.animationClips,[],[],{key:'horse',clip:c,timeMs:ms,frame:ms*c.fps/1000},undefined,resources);
 const camera={x:-220,y:-370,size:440};
 const diagnostics:any={parts:t.boneParts!.length,bones:t.bones.length,clips:[]};
 for(const c of clips){
  const frames:any[]=[];
  for(const left of [false,true]){
   const reg=createSvgAssetRegistry(c.name+left);let body='';
   for(let i=0;i<8;i++){const ms=c.durationMs*i/8,s=scene(c,ms,left);body+=`<g transform="translate(${i%4*320} ${Math.floor(i/4)*320})">${composeFrameSvg(s,camera,320,reg)}<text x="8" y="310" fill="white" font-size="14">${c.name} ${Math.round(ms)}ms</text></g>`;if(!left)frames.push({timeMs:ms,bones:Object.fromEntries([...s.skeleton.bones].map(([id,b])=>[id,worldBoneToMatrix(b)]))});}
   writeFileSync(resolve(out,c.name+'-'+(left?'left':'right')+'.png'),new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="1280" height="640">${reg.definitions()}${floor}${body}</svg>`).render().asPng());
  }
  diagnostics.clips.push({name:c.name,durationMs:c.durationMs,loops:c.loops,frames});
 }
 for(let f=0;f<72;f++){const reg=createSvgAssetRegistry('horse-motion'+f);let body='';for(const [i,c] of clips.entries())body+=`<g transform="translate(${i%2*440} ${Math.floor(i/2)*440})">${composeFrameSvg(scene(c,f*1000/24),camera,440,reg)}<text x="12" y="420" fill="white" font-size="20">${c.label}</text></g>`;writeFileSync(resolve(out,'motion',String(f).padStart(3,'0')+'.png'),new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="880" height="880">${reg.definitions()}${floor}${body}</svg>`).render().asPng());}
 const reg=createSvgAssetRegistry('horse-comparison');let body='';for(const [i,actor] of p.entities.entries()){const tt=p.templates.find((tt:any)=>tt.id===actor.templateId)!,c=p.animationClips.find((c:any)=>c.id===actor.activeAnimationClipId)??null;const s=evaluateExportScene(actor,tt,p.animationClips,p.items,[],{key:'size',clip:c,frame:0,timeMs:0},undefined,resources);body+=`<g transform="translate(${i*360} 0)">${composeFrameSvg(s,{x:-180,y:-280,size:360},360,reg)}<text x="8" y="350" fill="white" font-size="14">${actor.name}</text></g>`;}
 writeFileSync(resolve(out,'scale-comparison.png'),new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="${p.entities.length*360}" height="360">${reg.definitions()}${floor}${body}</svg>`).render().asPng());writeFileSync(resolve(out,'diagnostics.json'),JSON.stringify(diagnostics,null,2));
},900000);
