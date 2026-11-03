import type { AdminItem, Material, CraftingRecipe, AdminMerchant } from '../../services/content/models';
import type { DialogueDefinition } from '../../types/dialogue';
import type { QuestDefinition } from '../../types/quest';

export interface WorldStack { id: string; quantity: number }
export interface WorldMaterial { id: string; name: string; description: string; lore: string; hardness: number; density: number; durability: number; damageMultiplier: number; armorMultiplier: number }
export interface WorldItem { id: string; name: string; description: string; slot: string; damage: number; armor: number; price: number; composition: WorldStack[] }
export interface WorldRecipe { id: string; name: string; description: string; inputs: WorldStack[]; outputMaterials: WorldStack[]; outputItems: WorldStack[]; gold: number; seconds: number }
export interface WorldCondition { type: string; key: string }
export interface WorldChoice { id: string; text: string; nextNodeId: string | null; conditions: WorldCondition[]; actions: { type: string; questId: string }[] }
export interface WorldQuest { id: string; title: string; description: string; objectives: { id: string; type: string; targetId: string; text: string; count: number }[]; rewardGold: number; rewardItems: WorldStack[] }
export interface WorldContent {
  version: number; materials: WorldMaterial[]; items: WorldItem[]; recipes: WorldRecipe[];
  dialogues: { id: string; startNodeId: string; nodes: { id: string; text: string; choices: WorldChoice[] }[] }[];
  quests: WorldQuest[]; shops: { id: string; items: WorldStack[]; materials: { id: string; price: number }[] }[];
  mineMaterialId: string; mineCapacity: number; wellItemId: string; arenaNpcId: string;
}
export interface WorldCatalog { materials: Material[]; items: AdminItem[]; craftingRecipes: CraftingRecipe[]; dialogues: DialogueDefinition[]; quests: QuestDefinition[]; merchants: AdminMerchant[] }
export function compileWorldContent(source: WorldCatalog): WorldContent {
  const materials = source.materials.filter(m => m.isEnabled).map(m => ({ id: m.id, name: m.name, description: m.gameplayDescription, lore: m.loreDescription, hardness: m.craftingProperties?.physical?.hardness ?? 0, density: m.craftingProperties?.physical?.density ?? 0, durability: m.craftingProperties?.physical?.durability ?? 0, damageMultiplier: m.craftingProperties?.blacksmith?.damageMultiplier ?? 1, armorMultiplier: m.craftingProperties?.blacksmith?.armorMultiplier ?? 1 }));
  const items = source.items.filter(i => i.isEnabled && i.tags?.includes('new-world-v1')).map(i => {
    const composition = (i.composition ?? []).map(m => ({ id: m.materialId, quantity: m.quantity }));
    const main = materials.find(m => m.id === composition[0]?.id);
    if (!main || composition.some(p => !materials.some(m => m.id === p.id))) throw new Error(`${i.name}: заполните состав из существующих материалов.`);
    return { id: i.id, name: i.name, description: i.gameplayDescription, slot: i.type === 'weapon' ? 'Weapon' : i.type === 'armor' && i.slot === 'chest' ? 'Body' : 'none', damage: Math.round((i.damageMin ?? 0) * main.damageMultiplier), armor: Math.round((i.armorValue ?? 0) * main.armorMultiplier), price: i.price, composition };
  });
  const recipes = source.craftingRecipes.filter(r => r.status === 'active' && r.isEnabled !== false && r.tags?.includes('new-world-v1')).map(r => {
    if (r.inputItems.length || r.resultMode !== 'fixed' || r.successChance !== 100 || r.failureMode !== 'none') throw new Error(`${r.name}: случайные результаты и дополнительные предметы ещё не поддерживаются новой ковкой.`);
    return { id: r.id, name: r.name, description: r.description ?? '', inputs: r.inputMaterials.map(m => ({ id: m.materialId, quantity: m.quantity })), outputMaterials: r.outputMaterials.map(m => ({ id: m.materialId, quantity: m.quantity })), outputItems: r.outputItems.map(i => ({ id: i.itemId, quantity: i.quantity })), gold: r.goldCost ?? 0, seconds: r.timeSeconds ?? 3 };
  });
  const quests = source.quests.filter(q => q.status === 'active' && q.flags?.newWorld).map(q => {
    if (q.isRepeatable || q.conditions.length || q.rewards.some(r => !['gold','item'].includes(r.type))) throw new Error(`${q.title}: неподдерживаемое условие или награда.`);
    return { id: q.id, title: q.title, description: q.playerDescription, objectives: q.steps.flatMap(s => s.objectives.map(o => ({ id: o.id, type: o.type, targetId: o.targetId ?? '', text: o.description ?? o.text ?? '', count: o.requiredCount ?? 1 }))), rewardGold: q.rewards.filter(r => r.type === 'gold').reduce((n,r) => n + (r.amount ?? 0), 0), rewardItems: q.rewards.filter(r => r.type === 'item').map(r => ({ id: r.targetId ?? '', quantity: r.amount ?? 1 })) };
  });
  const dialogues = source.dialogues.filter(d => d.status === 'active').map(d => ({ id: d.id, startNodeId: d.startNodeId, nodes: d.nodes.map(n => {
    if (n.conditions?.length || n.actions?.length) throw new Error(`${d.title}: действия/условия узла требуют переноса; используйте реплики.`);
    return { id: n.id, text: n.text, choices: n.choices.map(ch => ({ id: ch.id, text: ch.text, nextNodeId: ch.nextNodeId ?? null, conditions: (ch.conditions ?? []).map(co => ({ type: co.type, key: co.key ?? '' })), actions: (ch.actions ?? []).map(a => ({ type: a.type, questId: a.questId ?? '' })) })) };
  }) }));
  const shops = source.merchants.filter(m => m.isEnabled).map(m => ({ id: m.id, items: m.items.filter(i => i.isEnabled).map(i => ({ id: i.itemId, quantity: i.stock ?? 0 })), materials: (m.materialTrades ?? []).filter(i => i.isEnabled && i.sells).map(i => ({ id: i.materialId, price: Math.round((source.materials.find(m => m.id === i.materialId)?.averageMarketPrice ?? 0) * (m.priceMultiplier ?? 1)) })) }));
  const rules = source.quests.find(q => q.flags?.newWorld && q.flags.worldRules)?.flags?.worldRules as Pick<WorldContent, 'mineMaterialId'|'mineCapacity'|'wellItemId'|'arenaNpcId'> | undefined;
  if (!rules) throw new Error('В каталоге нет настроек новой деревни.');
  return { version: 1, materials, items, recipes, dialogues, quests, shops, ...rules };
}
