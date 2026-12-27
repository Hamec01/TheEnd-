// @vitest-environment jsdom
import {it,expect} from 'vitest';
import {readFileSync,writeFileSync,mkdirSync} from 'node:fs';
import {resolve} from 'node:path';
import {Resvg} from '@resvg/resvg-js';
import {TOKEN_MODULES,tokenItems,tokenEntity,tokenTemplate,tokenClips,tokenPreviewAssets} from '../src/data/chibiTokenPack';
import {tokenWeaponAnimationName} from '../src/data/chibiTokenAnimations';
import {buildAnimationReview} from '../src/lib/animationReview';
import {setVisualResources} from '../src/lib/visualContent';
import {evaluateExportScene,exportFramePlan} from '../src/lib/exportFrames';

it('binds every equipped weapon, shield and working tool in the current equipment checklist to a real native action',()=>{
 const text=readFileSync('D:/TheEnd/engine/docs/materials/index.html','utf8');
 const list=new DOMParser().parseFromString(text,'text/html').querySelector('script#equipment')!.textContent!;
 const rows=list.split('\n').filter(l=>/^\[[ x]\]/.test(l.trim())).map(l=>{const [state,id,name,model]=l.split('|').map(v=>v.trim());return {state,id,name,model:id==='crossbow'?'materials_crossbow':model};});
 expect(rows).toHaveLength(31);
 const t=tokenTemplate(1),clips=tokenClips(t.id),items=tokenItems();
 const audit=rows.map(row=>{
   if(row.model.startsWith('chibi-hands-v1:'))return {...row,kind:'hand-palette',action:'8 hand poses × RIGHT/LEFT'};
   const m=TOKEN_MODULES.find(m=>m.id===row.model);expect(m,row.id).toBeDefined();
   if(!['token_main','token_off'].includes(m!.slot))return {...row,kind:m!.slot==='token_icon'?'inventory-icon':'follows-body',action:null};
   const action=tokenWeaponAnimationName(row.model);expect(action,row.id).toBeTruthy();expect(clips.some(c=>c.name===action),row.id).toBe(true);
   expect(items.find(i=>i.id==='token_item_'+row.model)!.tags).toContain('token-weapon-animation:'+action);
   return {...row,kind:'equipped-action',action};
 });
 const resources={assets:tokenPreviewAssets(),documents:[]};setVisualResources(resources);
 for(const row of audit.filter(a=>a.kind==='equipped-action'&&a.model.startsWith('materials_')&&!a.model.includes('drum')&&!a.model.includes('shield'))){
   const clip=clips.find(c=>c.name===row.action)!;
   for(const facing of ['right','left'] as const){
     const who=tokenEntity(row.name,1,{token_main:row.model},clip.name);who.appearance!.view=facing;
     for(const frame of exportFramePlan(who,t,clips,[clip.id])){
       const scene=evaluateExportScene(who,t,clips,items,[],frame,undefined,resources),head=scene.visuals.find(v=>v.anatomicalBody&&v.boneId==='head')!.worldBounds;
       const v=scene.visuals.find(v=>v.itemId==='token_item_'+row.model)!,b=v.worldBounds,dx=(head.maxX-head.minX)*.12,dy=(head.maxY-head.minY)*.12;
       // A crossbow is shouldered under the chin and its prod stands high far in front, so its box says little: follow the top of the stock.
       const [a,b2,c,d,e,f]=v.worldMatrix,over=row.model==='materials_crossbow'
         ? [0,15,30,45,60].map(x=>({x:a*x+c*22+e,y:b2*x+d*22+f})).some(q=>q.x<head.maxX-dx&&q.x>head.minX+dx&&q.y<head.maxY-dy&&q.y>head.minY+dy)
         : b.minX<head.maxX-dx&&b.maxX>head.minX+dx&&b.minY<head.maxY-dy&&b.maxY>head.minY+dy;
       expect(over,row.id+'/'+facing+'/'+frame.timeMs).toBe(false);
     }
   }
 }
 if(!process.env.EQUIPMENT_ACTION_REVIEW)return;
 const out=resolve(process.env.EQUIPMENT_ACTION_REVIEW),folder=resolve('public/asset-packs/chibi-tokens-v1');mkdirSync(out,{recursive:true});
 const assets=tokenPreviewAssets();for(const a of Object.values(assets))a.dataUri='data:image/png;base64,'+readFileSync(resolve(folder,a.dataUri.split('/').at(-1)!)).toString('base64');
 setVisualResources({assets,documents:[]});
 const entities=[];const reviewed=new Set<string>();
 for(const row of audit.filter(a=>a.kind==='equipped-action')){
   if(reviewed.has(row.model)||['materials_crossbow','materials_long_bow','weapons_0'].includes(row.model))continue;
   reviewed.add(row.model);
   const m=TOKEN_MODULES.find(m=>m.id===row.model)!,clip=clips.find(c=>c.name===row.action)!;
   const entity=tokenEntity(row.name,1,{token_eyes:'face_1',token_hair:'hair_1',token_nose:'face_9',token_torso:'clothes_1',[m.slot]:m.id},clip.name);
   entities.push(entity);
   if(process.env.EQUIPMENT_REVIEW_IDS&&!process.env.EQUIPMENT_REVIEW_IDS.split(',').includes(row.model))continue;
   const review=buildAnimationReview({entity,template:t,clips,clip,items,options:{mode:'rig',showEquipment:true,markers:true,depthShading:true}});
   for(const sheet of review.sheets)writeFileSync(resolve(out,row.model+'-'+sheet.facing+'-review.png'),new Resvg(sheet.svg,{fitTo:{mode:'width',value:960}}).render().asPng());
   writeFileSync(resolve(out,row.model+'-review.json'),JSON.stringify(review.report,null,2));
 }
 writeFileSync(resolve(out,'equipment-animation-audit.json'),JSON.stringify({checklistCount:rows.length,reviewedModels:[...reviewed],equipment:audit,entities},null,2));
 writeFileSync(resolve(out,'equipment-project-definitions.json'),JSON.stringify({items,animationClips:clips,templates:[t]}));
},180000);
