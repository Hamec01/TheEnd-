import { it, expect } from "vitest";
import { readFileSync, writeFileSync } from "node:fs";
import { resolve } from "node:path";
import { TOKEN_ANIMATIONS, TOKEN_LEGACY_ANIMATIONS, TOKEN_ANIMATION_ALIASES, canonicalTokenAnimationName, tokenAnimationTaskMatches } from "../src/data/chibiTokenAnimations";
import { TOKEN_WORK_ACTIONS } from "../src/data/chibiWorkAnimations";
import { tokenClips, tokenEntity, deduplicateTokenProjectAnimations } from "../src/data/chibiTokenPack";
import { animationMotionSignature, deduplicateAnimations } from "../src/lib/animationDuplicates";
import { resolveClipPose } from "../src/lib/animationRuntime";
import type { Project } from "../src/domain/types";
import {TOKEN_RANGED_ANIMATIONS} from '../src/data/tokenRangedAnimations';
import {TOKEN_FACE_ANIMATIONS} from '../src/data/tokenFaceAnimations';

const addedClips=TOKEN_RANGED_ANIMATIONS.length+TOKEN_FACE_ANIMATIONS.length+1; // New equipment, faces and the distinct staff walk.

it("removes 84 repeated motions, including tempo copies, but retains meaningful controls",()=>{
  expect(TOKEN_LEGACY_ANIMATIONS).toHaveLength(194+addedClips);
  expect(TOKEN_ANIMATIONS).toHaveLength(110+addedClips);
  expect(Object.keys(TOKEN_ANIMATION_ALIASES)).toHaveLength(86); // 84 removed clips + two forge bindings
  expect(new Set(TOKEN_ANIMATIONS.map(animationMotionSignature)).size).toBe(TOKEN_ANIMATIONS.length);
  expect(canonicalTokenAnimationName("full_draw_shot")).toBe("bow_attack");
  expect(canonicalTokenAnimationName("axe_block_low")).toBe("sword_block_low");
  expect(canonicalTokenAnimationName("sword_attack_run")).toBe("sword_attack_run");
  const base=structuredClone(TOKEN_ANIMATIONS[0]);
  const variants=[{...base,loops:!base.loops}, {...base,equipmentDepth:[{slotId:"token_main",keyframes:[{timeMs:0,slot:"BODY_BACK" as const}]}]}, {...base,attachments:[{boneId:"head",keyframes:[{timeMs:0,name:"alternate"}]}]}];
  for(const v of variants) expect(deduplicateAnimations([base,v]).unique).toHaveLength(2);
});

it("preserves every removed trajectory and keeps all professions reachable through unique clips",()=>{
  for(const [alias,name] of Object.entries(TOKEN_ANIMATION_ALIASES)) {
    const old=TOKEN_LEGACY_ANIMATIONS.find(c=>c.name===alias), canonical=TOKEN_ANIMATIONS.find(c=>c.name===name)!;
    if (!old) {
      expect(["forge_work", "forge_craft"]).toContain(alias);
      expect(name).toBe("anvil_hammer");
      expect(canonical).toBeDefined();
      continue;
    }
    for(let i=0;i<=20;i++) {
      const a=resolveClipPose(old,old.durationMs*i/20), b=resolveClipPose(canonical,canonical.durationMs*i/20);
      for(const bone of new Set([...a.keys(),...b.keys()])) for(const [key,value] of Object.entries({tx:0,ty:0,rotation:0,scaleX:1,scaleY:1})) {
        const field=key as "tx"|"ty"|"rotation"|"scaleX"|"scaleY";
        expect(Math.abs((a.get(bone)?.[field]??value)-(b.get(bone)?.[field]??value)),`${alias}/${bone}/${i}`).toBeLessThan(.02);
      }
    }
    expect(tokenEntity(alias,0,{},alias).activeAnimationClipId).toBe(`chibi_token_skin_0__${name}`);
  }
  for(const action of TOKEN_WORK_ACTIONS) {
    const name=canonicalTokenAnimationName(action.name);
    expect(TOKEN_ANIMATIONS.some(c=>c.name===name),action.name).toBe(true);
    expect(tokenAnimationTaskMatches(name,action.task),action.name).toBe(true);
  }
});

it("migrates saved references, preserves authored aliases and canonical overrides, and is idempotent",()=>{
  const template="chibi_token_skin_0", oldId=`${template}__full_draw_shot`, newId=`${template}__bow_attack`;
  const raw=structuredClone(tokenClips(template,true));
  const custom=structuredClone(raw.find(c=>c.name==="attack")!);
  custom.layers[0].tracks[0].keyframes[1].transform.tx=999;
  const project={animationClips:raw.map(c=>c.id===custom.id?custom:c),entities:[{activeAnimationClipId:oldId}],items:[{animationClipId:oldId}],stateMachines:[{states:[{clipId:oldId}]}],editorMeta:{bindings:[{clipId:oldId}],selectedClipIds:[oldId],activeClipId:oldId,note:oldId}} as unknown as Project;
  const remapped=deduplicateTokenProjectAnimations(project);
  expect(remapped[oldId]).toBe(newId);
  expect(project.animationClips).toHaveLength(TOKEN_ANIMATIONS.length+1);
  expect(project.animationClips.find(c=>c.id===custom.id)).toEqual(custom);
  expect(project.entities[0].activeAnimationClipId).toBe(newId);
  expect(project.items[0].animationClipId).toBe(newId);
  expect(project.stateMachines[0].states[0].clipId).toBe(newId);
  expect((project.editorMeta as unknown as {note:string}).note).toBe(oldId);
  expect((project.editorMeta as unknown as {selectedClipIds:string[]}).selectedClipIds).toEqual([newId]);
  expect((project.editorMeta as unknown as {activeClipId:string}).activeClipId).toBe(newId);
  const before=JSON.stringify(project);deduplicateTokenProjectAnimations(project);expect(JSON.stringify(project)).toBe(before);
  const overriding=structuredClone(tokenClips(template,true));
  overriding.find(c=>c.name==="bow_attack")!.layers[0].tracks[0].keyframes[1].transform.tx=123;
  const p={animationClips:overriding} as Project;
  deduplicateTokenProjectAnimations(p);
  expect(p.animationClips.some(c=>c.id===oldId)).toBe(true);
});

it.skipIf(!process.env.CHIBI_DEDUP_EXPORT)("exports a unique catalog and removal report for packaging",()=>{
  const folder=resolve("public/asset-packs/chibi-tokens-v1");
  writeFileSync(resolve(folder,".animations-dedup.pending"),JSON.stringify(TOKEN_ANIMATIONS,null,2));
  writeFileSync(resolve(folder,".animation-aliases.pending"),JSON.stringify(TOKEN_ANIMATION_ALIASES,null,2));
  const groups=TOKEN_ANIMATIONS.map(c=>({name:c.name,label:c.label,durationMs:c.durationMs,removed:TOKEN_LEGACY_ANIMATIONS.filter(old=>TOKEN_ANIMATION_ALIASES[old.name]===c.name).map(old=>({name:old.name,label:old.label,durationMs:old.durationMs}))})).filter(g=>g.removed.length);
  writeFileSync(resolve(folder,"animation-deduplication.json"),JSON.stringify({original:167,unique:TOKEN_ANIMATIONS.length,removed:Object.keys(TOKEN_ANIMATION_ALIASES).length,groups},null,2));
  const project=JSON.parse(readFileSync(resolve(folder,"asset-composer-project.json"),"utf8")) as Project;
  deduplicateTokenProjectAnimations(project);
  writeFileSync(resolve(folder,".deduplicated-project.pending"),JSON.stringify(project));
});

it.skipIf(!process.env.CHIBI_VALIDATE_PACKAGE)("ships only canonical clips and valid references in the saved project",()=>{
  const folder=resolve("public/asset-packs/chibi-tokens-v1");
  const catalog=JSON.parse(readFileSync(resolve(folder,"animations.json"),"utf8"));
  expect(catalog).toEqual(JSON.parse(JSON.stringify(TOKEN_ANIMATIONS)));
  expect(JSON.parse(readFileSync(resolve(folder,"animation-aliases.json"),"utf8"))).toEqual(TOKEN_ANIMATION_ALIASES);
  const project=JSON.parse(readFileSync(resolve(folder,"asset-composer-project.json"),"utf8")) as Project;
  const chibi=project.animationClips.filter(c=>c.skeletonFamily==="chibi_token_v1");
  expect(chibi).toHaveLength(TOKEN_ANIMATIONS.length*4);
  expect(chibi.every(c=>!TOKEN_ANIMATION_ALIASES[c.name])).toBe(true);
  const ids=new Set(project.animationClips.map(c=>c.id));
  for(const e of project.entities) if(e.activeAnimationClipId) expect(ids.has(e.activeAnimationClipId),e.name).toBe(true);
  const before=JSON.stringify(project);deduplicateTokenProjectAnimations(project);expect(JSON.stringify(project)).toBe(before);
});
