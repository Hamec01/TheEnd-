import { getContentCollection } from '../../services/content/contentApi';
import type { NpcDefinition } from '../../types/npc';
import type { Placement, VillageNpcDefinition, VillageProject } from './villageApi';
import { compileWorldContent, type WorldCatalog } from './worldContent';

const localSprite = (value: string | undefined) => !!value && value.startsWith('/assets/') && !value.includes('..') && /\.(png|webp)$/i.test(value);
export function npcVisualSnapshot(npc: NpcDefinition): VillageNpcDefinition {
  if (npc.status !== 'active' || !localSprite(npc.worldSpriteRightUrl) || !localSprite(npc.worldSpriteLeftUrl)) throw new Error(`${npc.name}: в админке нужны статус active и спрайты открытого мира RIGHT/LEFT.`);
  return { id: npc.id, name: npc.name, description: npc.description, spriteRightUrl: npc.worldSpriteRightUrl!, spriteLeftUrl: npc.worldSpriteLeftUrl!, updatedAt: npc.updatedAt,
    personality: npc.personality ?? '', dialogueId: npc.dialogueId ?? npc.dialogues?.[0]?.dialogueId ?? null, shopId: npc.traderId ?? null, recipeIds: npc.worldRecipeIds ?? [], routine: npc.worldRoutine ?? [], hp: npc.combat?.hp ?? 36, damage: npc.combat?.damageMin ?? 6, aggressionRadius: npc.behavior?.aggressionRadius ?? 7, fleeAtHpPercent: npc.behavior?.fleeAtHpPercent ?? 0 };
}
export function hasNpcVisual(npc: NpcDefinition) { return npc.status === 'active' && localSprite(npc.worldSpriteRightUrl) && localSprite(npc.worldSpriteLeftUrl); }
export async function loadAdminNpcs() { return getContentCollection<NpcDefinition>('npcs'); }
export function bindAdminNpc(project: VillageProject, object: Placement, npc: NpcDefinition) {
  const definition = npcVisualSnapshot(npc);
  project.npcDefinitions = [...(project.npcDefinitions ?? []).filter(n => n.id !== definition.id), definition];
  const target = project.objects.find(o => o.id === object.id)!;
  target.npcId = definition.id; target.name = definition.name;
}
export function refreshNpcSnapshot(project: VillageProject, catalogue: NpcDefinition[]) {
  const next = structuredClone(project);
  next.npcDefinitions = [];
  for (const object of next.objects.filter(o => o.npcId)) {
    const npc = catalogue.find(n => n.id === object.npcId);
    if (!npc) throw new Error(`${object.name}: запись NPC ${object.npcId} не найдена в админке.`);
    bindAdminNpc(next, object, npc);
  }
  return next;
}
export async function prepareNpcPreview(project: VillageProject) {
  const catalogue = await loadAdminNpcs();
  const next = project.objects.some(o => o.npcId) ? refreshNpcSnapshot(project, catalogue) : structuredClone(project);
  const keys = ['materials','items','craftingRecipes','dialogues','quests','merchants'] as const;
  const entries = await Promise.all(keys.map(async key => [key, await getContentCollection(key)]));
  const source = Object.fromEntries(entries) as unknown as WorldCatalog;
  if (source.quests.some(q => q.flags?.newWorld)) {
    next.content = compileWorldContent(source);
    const arenaNpc = catalogue.find(n => n.id === next.content!.arenaNpcId);
    if (arenaNpc && !next.npcDefinitions?.some(n => n.id === arenaNpc.id)) next.npcDefinitions = [...(next.npcDefinitions ?? []), npcVisualSnapshot(arenaNpc)];
  }
  return next;
}
export async function loadVillageExample(project: VillageProject) {
  const catalogue = await loadAdminNpcs();
  for (const object of project.objects) {
    const npc = catalogue.find(n => n.id === `npc_village_${object.kind}_v1`);
    if (npc && hasNpcVisual(npc)) bindAdminNpc(project, object, npc);
  }
  return prepareNpcPreview(project);
}
