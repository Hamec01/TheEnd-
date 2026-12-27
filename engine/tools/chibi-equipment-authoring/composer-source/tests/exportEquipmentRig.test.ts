// @vitest-environment jsdom
import {it,expect} from 'vitest';
import {readFileSync,writeFileSync} from 'node:fs';
import {resolve} from 'node:path';
import {tokenItems,tokenPreviewAssets} from '../src/data/chibiTokenPack';
import {buildRigManifest,buildRigAnimations,RIG_AGES} from '../src/lib/theEndRigPack';
import {setVisualResources} from '../src/lib/visualContent';

it.skipIf(!process.env.EQUIPMENT_RIG_EXPORT)('exports current equipment fitting and clips while retaining every existing baked appearance',()=>{
 const pack=resolve('public/asset-packs/chibi-tokens-v1'),rig=resolve('public/asset-packs/chibi-rig-v1');
 const previous=JSON.parse(readFileSync(resolve(rig,'manifest.json'),'utf8'));
 const assets=tokenPreviewAssets();for(const a of Object.values(assets))a.dataUri='data:image/png;base64,'+readFileSync(resolve(pack,a.dataUri.split('/').at(-1)!)).toString('base64');
 const resources={assets,documents:[]};setVisualResources(resources);
 const manifest={...buildRigManifest(tokenItems(),resources,[]),looks:previous.looks};
 expect(manifest.looks.map((l:{id:string})=>l.id)).toEqual(['ranger','knight','viking','citizen','mage','paladin','scout','trader']);
 expect(manifest.modules.materials_crossbow.atlas).toBe('materials_crossbow');
 for(const age of RIG_AGES){
   const animations=buildRigAnimations(age);
   expect(animations).toHaveProperty('longbow_shoot');expect(animations).toHaveProperty('crossbow_shoot_reload');expect(animations).toHaveProperty('drum_play');
   writeFileSync(resolve(rig,'animations-'+age+'.json'),JSON.stringify(animations));
 }
 writeFileSync(resolve(rig,'manifest.json'),JSON.stringify(manifest));
 writeFileSync('D:/TheEnd/engine/assets/chibi-equipment-v1/animation-review/rig-modules.json',JSON.stringify(manifest,null,2));
},120000);
