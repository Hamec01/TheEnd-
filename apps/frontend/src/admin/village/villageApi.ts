export interface Point { x: number; z: number }
export interface Placement { id: string; kind: string; name: string; position: Point; scale?: number; rotation?: number; renderLayer?: number; collisionRadius?: number | null; appearance?: string | null; dialogue?: string | null; questTargetId?: string | null; arenaId?: string | null; npcId?: string | null }
export interface TerrainStroke { material: string; radius: number; points: Point[] }
export interface VillageNpcDefinition { id: string; name: string; description: string; spriteRightUrl: string; spriteLeftUrl: string; updatedAt: string; personality?: string; dialogueId?: string | null; shopId?: string | null; recipeIds?: string[]; routine?: { activity: string; speech: string; offset: Point; seconds: number }[]; hp?: number; damage?: number; aggressionRadius?: number; fleeAtHpPercent?: number }
export interface VillageProject { version: number; name: string; width: number; depth: number; spawn: Point; terrain: string[]; terrainStrokes?: TerrainStroke[]; objects: Placement[]; npcDefinitions?: VillageNpcDefinition[]; content?: import('./worldContent').WorldContent | null }
export interface Enemy { id: string; position: Point; hp: number; maxHp: number; windup: number; attackPoint: Point; arena: boolean; npcId?: string; activity?: string }
export interface VillageWeapon { id: string; name: string; damage: number; buyPrice: number | null; legacySourceId: string | null }
export interface VillageSkill { id: string; name: string; key: string; inputMode: import('./skillInput').SkillInputMode; range: number }
export interface VillageState {
  mode: 'exploration' | 'combat'; facingLeft?: boolean;
  orderKind: 'idle' | 'move' | 'attack' | 'interact'; orderTargetId: string | null; destination: Point | null;
  interactionObjectId: string | null; interactionSerial: number;
  player: Point; hp: number; gold: number; ore: number; mineRemaining: number; potions: number; forgedSword: boolean;
  bag: { itemId: string; quantity: number }[]; equippedWeaponId: string | null;
  equippedBodyId?: string | null; materials?: import('./worldContent').WorldStack[];
  quests?: { id: string; status: string; progress: Record<string, number> }[];
  npcs?: { objectId: string; position: Point; activity: string; speech: string; facingLeft: boolean }[];
  craft?: { recipeId: string; maker: string; targetId: string; remaining: number } | null;
  dialogueObjectId?: string | null; dialogueNodeId?: string | null; shopPurchases?: Record<string,number>;
  quest: string; arenaActive: boolean; attackCooldown: number; castCooldown: number; swingTime: number; swingDirection: Point;
  message: string; enemies: Enemy[]; projectiles: { position: Point }[];
}
export interface Preview { id: string; project: VillageProject; state: VillageState }
export const distance = (a: Point, b: Point) => Math.hypot(a.x - b.x, a.z - b.z);
const base = 'http://127.0.0.1:5387/api/editor/village';
export async function villageApi<T>(path: string, body?: unknown, signal?: AbortSignal): Promise<T> {
  const response = await fetch(`${base}/${path}`, { method: body === undefined ? 'GET' : 'POST', headers: body === undefined ? undefined : { 'Content-Type': 'application/json' }, body: body === undefined ? undefined : JSON.stringify(body), signal: signal ? AbortSignal.any([signal, AbortSignal.timeout(8000)]) : AbortSignal.timeout(8000) });
  const text = await response.text();
  const result = text ? JSON.parse(text) : null;
  if (!response.ok) throw new Error(result?.error ?? `Ошибка C# службы: ${response.status}`);
  return result as T;
}
export function downloadVillage(value: unknown, name: string) {
  const url = URL.createObjectURL(new Blob([JSON.stringify(value, null, 2)], { type: 'application/json' }));
  const link = document.createElement('a'); link.href = url; link.download = name; link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
export const labels: Record<string, string> = { npc: 'NPC', arena: 'Арена', forge: 'Кузня', house: 'Дом', well: 'Колодец', mine: 'Шахта', blacksmith: 'Кузнец', elder: 'Квестодатель', guard: 'Страж', enemy: 'Враг', tree: 'Дерево' };
export const npcKinds = ['npc', 'elder', 'blacksmith', 'guard', 'enemy'];
