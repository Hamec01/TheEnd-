import type { Entity, Item, Matrix2D, Template } from "@/domain/types";
import { TOKEN_MODULES, tokenClips, tokenEntity, tokenTemplate } from "@/data/chibiTokenPack";
import { tokenWeaponAnimationName } from "@/data/chibiTokenAnimations";
import atlasData from "../../public/asset-packs/chibi-tokens-v1/atlases.json";
import { evaluateSkeleton } from "./evaluationPipeline";
import { resolveClipPose } from "./animationRuntime";
import { evaluateExportScene } from "./exportFrames";
import { inverse, multiply, translation, worldBoneToMatrix } from "./matrixUtils";
import { tokenExpressionAt } from "./chibiFace";
import { isTokenTwoHanded } from "./chibiEquipment";
import { createSvgAssetRegistry, visualSvg } from "./visualRenderer";
import type { VisualResources } from "./visualContent";
import {buildRigMouthSheet,rigFaceFrameKey} from './theEndRigMouths';

/**
 * Pack for the THE END engine: everything except the head is assembled at runtime from the shared atlases and
 * bone poses, so swords and clothes change in the game, every clip is available and copies of an NPC share one look.
 * The head (face, hair, hat, masks) is rendered here per look, hat and expression, exactly as the editor draws it.
 */
export const RIG_AGES = ["child", "teen", "adult", "elder"] as const;
export const RIG_EXPRESSIONS = ["neutral", "happy", "angry", "sad", "surprised", "pain", "disgust", "blink"] as const;
/** Head cell in head-bone units. Wide enough for plumes and long hair. */
export const RIG_HEAD_RECT = [-140, -260, 280, 320] as const;
const HEAD_CELL = { width: 560, height: 640 };
const round = (m: readonly number[]) => m.map(n => Math.round(n * 10000) / 10000);

export interface RigLookRequest { id: string; entity: Entity; allHats?: boolean }

function poseEntity(age: typeof RIG_AGES[number], clipName: string) { return tokenEntity("pose", 0, {}, clipName, {}, "male", age); }

function headVisuals(scene: ReturnType<typeof evaluateExportScene>, template: Template) {
  const headSlots = new Set(template.slots.filter(s => s.boneId === "head").map(s => s.id));
  return scene.visuals.filter(v => v.boneId === "head" || (v.slotId && headSlots.has(v.slotId)));
}

/** Module quad in its bone's space: what the editor really does at rest, not a re-derivation of its fitting rules. */
function moduleLocals(template: Template, items: Item[], resources: VisualResources) {
  const clips = tokenClips(template.id), idle = clips.find(c => c.name === "idle")!;
  const spec = { key: "rest", clip: idle, frame: 0, timeMs: 0 };
  const boneOf = (slot: string) => template.slots.find(s => s.id === slot)!.boneId;
  const headSlots = new Set(template.slots.filter(s => s.boneId === "head").map(s => s.id));
  const modules: Record<string, unknown> = {};
  for (const m of TOKEN_MODULES) {
    // Inventory-only jewellery has its own Composer template, outside the character rig.
    if (!template.slots.some(slot => slot.id === m.slot)) continue;
    // A closed helmet and two-handed rules are read by the engine; here each module stands alone.
    const entity = tokenEntity("rest", 0, { [m.slot]: m.id }, "idle");
    const scene = evaluateExportScene(entity, template, clips, items, [], spec, undefined, resources);
    const visual = scene.visuals.find(v => v.slotId === m.slot && v.itemId === `token_item_${m.id}`);
    const atlas = (atlasData as Record<string, { rects: number[][] }>)[m.atlas];
    const base = { atlas: m.atlas, rect: atlas.rects[m.index], mirror: !!m.mirror, slot: m.slot, bone: boneOf(m.slot), name: m.name, category: m.category,
      weaponClip: tokenWeaponAnimationName(m.id) ?? undefined, twoHanded: isTokenTwoHanded(`token_item_${m.id}`) || undefined, head: headSlots.has(m.slot) || undefined };
    if (!visual) { modules[m.id] = { ...base, local: null, size: [m.width, m.height] }; continue; }
    const bone = worldBoneToMatrix(scene.skeleton.bones.get(boneOf(m.slot))!);
    const b = visual.localBounds;
    modules[m.id] = { ...base, size: [b.maxX - b.minX, b.maxY - b.minY], local: round(multiply(multiply(inverse(bone), visual.worldMatrix), translation(b.minX, b.minY))) };
  }
  return modules;
}

function bodies(items: Item[], resources: VisualResources) {
  return [0, 1, 2, 3].map(skin => {
    const template = tokenTemplate(skin), clips = tokenClips(template.id), idle = clips.find(c => c.name === "idle")!;
    const scene = evaluateExportScene(tokenEntity("rest", skin, {}, "idle"), template, clips, items, [], { key: "rest", clip: idle, frame: 0, timeMs: 0 }, undefined, resources);
    const visual = scene.visuals.find(v => v.id === "part__token_body");
    if (!visual) throw new Error("Нет основы тела чиби.");
    const b = visual.localBounds, bone = worldBoneToMatrix(scene.skeleton.bones.get("chest")!);
    return { atlas: "anatomy", rect: (atlasData as Record<string, { rects: number[][] }>).anatomy.rects[skin + 4], bone: "chest", size: [b.maxX - b.minX, b.maxY - b.minY],
      local: round(multiply(multiply(inverse(bone), visual.worldMatrix), translation(b.minX, b.minY))) };
  });
}

export function buildRigAnimations(age: typeof RIG_AGES[number], onlyClips?: string[]) {
  const template = tokenTemplate(), clips = tokenClips(template.id);
  const result: Record<string, unknown> = {};
  for (const clip of clips) {
    if (onlyClips && !onlyClips.includes(clip.name)) continue;
    const entity = poseEntity(age, clip.name);
    const count = Math.max(1, Math.ceil(clip.durationMs * clip.fps / 1000));
    const faces: string[] = [];
    const frames = Array.from({ length: count }, (_, frame) => {
      const timeMs = frame * 1000 / clip.fps;
      const skeleton = evaluateSkeleton(template.bones, resolveClipPose(clip, timeMs), entity.bodyMorphs, entity.appearance);
      const expression = tokenExpressionAt(entity, { clip, timeMs } as never);
      faces.push(rigFaceFrameKey(expression));
      return Object.fromEntries([...skeleton.bones].map(([id, bone]) => [id, round(worldBoneToMatrix(bone))]));
    });
    result[clip.name] = { label: clip.label, fps: clip.fps, durationMs: clip.durationMs, loops: clip.loops, frames, faces,
      depth: Object.fromEntries((clip.equipmentDepth ?? []).filter(track => !track.partId).map(track => [track.slotId, track.keyframes.filter(k => !k.facing || k.facing === "right").map(k => [k.timeMs, k.slot])])) };
  }
  return result;
}

/** One sheet per look: a cell for every hat and expression. Copies of an NPC use the same look. */
export function buildRigLookSheet(request: RigLookRequest, items: Item[], resources: VisualResources) {
  const original = request.entity, skin = Number(original.templateId.split("_").at(-1));
  const template = tokenTemplate(skin), clips = tokenClips(template.id), idle = clips.find(c => c.name === "idle")!;
  const own = original.slots.find(s => s.slotId === "token_headgear")?.itemId?.replace("token_item_", "") ?? "";
  const hats = request.allHats ? ["", ...TOKEN_MODULES.filter(m => m.slot === "token_headgear").map(m => m.id)] : [...new Set(["", own])];
  const cells: { key: string; svg: string; x: number; y: number }[] = [];
  const columns = RIG_EXPRESSIONS.length * Math.min(2, Math.max(1, Math.ceil(hats.length / 6)));
  const registry = createSvgAssetRegistry(`rig_${request.id}`);
  let index = 0;
  for (const hat of hats) for (const expression of RIG_EXPRESSIONS) {
    const entity: Entity = structuredClone(original);
    entity.appearance = { ...entity.appearance!,view:'right', tokenFace: { emotion: expression === "blink" ? "neutral" : expression, blink: expression === "blink", mouthMotion: true,showMouth:false } as never };
    entity.slots = entity.slots.map(s => s.slotId === "token_headgear" ? { ...s, itemId: hat ? `token_item_${hat}` : null } : s);
    const timeMs = expression === "blink" ? Math.min(1100, idle.durationMs * .6) : 325;
    const scene = evaluateExportScene(entity, template, [idle], items, [], { key: "head", clip: idle, frame: 0, timeMs }, undefined, resources);
    const head = inverse(worldBoneToMatrix(scene.skeleton.bones.get("head")!));
    const svg = headVisuals(scene, template).map(v => visualSvg({ ...v, worldMatrix: multiply(head, v.worldMatrix) as Matrix2D,
      occlusionMasks: v.occlusionMasks?.map(mask => ({ ...mask, worldMatrix: multiply(head, mask.worldMatrix) as Matrix2D })) }, 2, registry)).join("");
    cells.push({ key: `${hat}/${expression}`, svg, x: index % columns * HEAD_CELL.width, y: Math.floor(index / columns) * HEAD_CELL.height });
    index++;
  }
  const width = columns * HEAD_CELL.width, height = Math.ceil(cells.length / columns) * HEAD_CELL.height;
  const [hx, hy, hw, hh] = RIG_HEAD_RECT;
  const body = cells.map(c => `<svg x="${c.x}" y="${c.y}" width="${HEAD_CELL.width}" height="${HEAD_CELL.height}" viewBox="${hx} ${hy} ${hw} ${hh}">${c.svg}</svg>`).join("");
  const mouths=buildRigMouthSheet(original,hats,items,resources);
  return {
    svg: `<svg xmlns="http://www.w3.org/2000/svg" width="${width}" height="${height}">${registry.definitions()}${body}</svg>`,
    heads: Object.fromEntries(cells.map(c => [c.key, [c.x, c.y, HEAD_CELL.width, HEAD_CELL.height]])),
    width, height,
    mouthSvg:mouths.svg,mouthWidth:mouths.width,mouthHeight:mouths.height,mouths:mouths.frames,
    slots: Object.fromEntries(original.slots.filter(s => s.itemId).map(s => [s.slotId, s.itemId!.replace("token_item_", "")])),
    skin, sex: original.appearance?.sex ?? "male", age: original.appearance?.tokenAge ?? "adult", name: original.name, id: request.id,
  };
}

export function buildRigManifest(items: Item[], resources: VisualResources, looks: ReturnType<typeof buildRigLookSheet>[], atlases: string[] = Object.keys(atlasData), atlasFolder = "../chibi-tokens-v1/") {
  const template = tokenTemplate();
  const allModules = moduleLocals(template, items, resources) as Record<string, { atlas: string }>;
  const data = atlasData as Record<string, { file: string; width: number; height: number }>;
  return {
    format: "theend-chibi-rig", version: 1, rig: "chibi_token_v1", status: "art-candidate", unitsPerMetre: 100, headRect: RIG_HEAD_RECT,
    slotOrder: Object.fromEntries(template.slots.map(s => [s.id, s.zIndex])),
    atlases: Object.fromEntries(atlases.map(id => [id, { file: atlasFolder + data[id].file, width: data[id].width, height: data[id].height }])),
    modules: Object.fromEntries(Object.entries(allModules).filter(([, m]) => atlases.includes(m.atlas))),
    bodies: bodies(items, resources),
    ages: Object.fromEntries(RIG_AGES.map(age => [age, `animations-${age}.json`])),
    looks: looks.map(l => ({ id: l.id, name: l.name, age: l.age, sex: l.sex, skin: l.skin, slots: l.slots, sheet: `looks/${l.id}.png`, sheetSize: [l.width, l.height], heads: l.heads,mouthSheet:`looks/${l.id}-mouths.png`,mouthSheetSize:[l.mouthWidth,l.mouthHeight],mouths:l.mouths })),
  };
}

/** What the editor itself draws for sampled frames, for the engine's parity test: everything on the head becomes one "head" entry. */
export function buildRigParity(entity: Entity, clipNames: string[], items: Item[], resources: VisualResources) {
  const skin = Number(entity.templateId.split("_").at(-1)), template = tokenTemplate(skin), clips = tokenClips(template.id);
  const headSlots = new Set(template.slots.filter(s => s.boneId === "head").map(s => s.id));
  return clipNames.flatMap(name => {
    const clip = clips.find(c => c.name === name)!;
    const count = Math.max(1, Math.ceil(clip.durationMs * clip.fps / 1000));
    return [0, Math.floor(count / 3), Math.floor(count * 2 / 3)].map(frame => {
      const timeMs = frame * 1000 / clip.fps;
      const posed = { ...entity, activeAnimationClipId: clip.id };
      const scene = evaluateExportScene(posed, template, clips, items, [], { key: "parity", clip, frame, timeMs }, undefined, resources);
      const quads: { module: string; matrix: number[] }[] = [];
      for (const v of scene.visuals) {
        if (v.boneId === "head" || (v.slotId && headSlots.has(v.slotId))) { if (!quads.some(q => q.module === "head")) quads.push({ module: "head", matrix: round(worldBoneToMatrix(scene.skeleton.bones.get("head")!)) }); continue; }
        const b = v.localBounds;
        quads.push({ module: v.itemId ? v.itemId.replace("token_item_", "") : "body", matrix: round(multiply(v.worldMatrix, translation(b.minX, b.minY))) });
      }
      return { clip: name, frame, quads };
    });
  });
}
