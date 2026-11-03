import type { Placement, VillageProject, VillageState } from './villageApi';
import type { WorldCondition, WorldContent } from './worldContent';

export type WorldCommand = { action: string; targetId?: string; itemId?: string; recipeId?: string; choiceId?: string; maker?: string; enemyCount?: number; difficulty?: number };
function available(cond: WorldCondition, content: WorldContent, state: VillageState) {
  const run = state.quests?.find(q => q.id === cond.key), quest = content.quests.find(q => q.id === cond.key);
  if (cond.type === 'quest_not_started') return !run;
  if (cond.type === 'quest_active') return run?.status === 'active';
  if (cond.type === 'quest_completed') return run?.status === 'completed';
  return cond.type === 'quest_ready' && run?.status === 'active' && quest?.objectives.every(o => (run.progress[o.id] ?? 0) >= o.count && (o.type !== 'collect_item' || state.bag.some(i => i.itemId === o.targetId && i.quantity >= o.count)));
}
export function WorldQuestJournal({ content, state }: { content: WorldContent; state: VillageState }) {
  return <section aria-label="Журнал заданий"><h4>Задания</h4>{!state.quests?.length && <p>Поговорите с жителями: у каждого своя история.</p>}{state.quests?.map(run => {
    const q = content.quests.find(q => q.id === run.id); if (!q) return null;
    return <details key={q.id} open={run.status === 'active'}><summary>{q.title} · {run.status === 'completed' ? 'Выполнено' : 'В работе'}</summary><p>{q.description}</p><ul>{q.objectives.map(o => <li key={o.id}>{o.text} · {run.progress[o.id] ?? 0}/{o.count}</li>)}</ul><small>Награда: {q.rewardGold} монет. Вернитесь к заказчику после выполнения целей.</small></details>;
  })}</section>;
}
export function WorldGameplayPanel({ project, state, object, count, difficulty, onCount, onDifficulty, onCommand, onClose }: {
  project: VillageProject; state: VillageState; object: Placement; count: number; difficulty: number; onCount: (n: number) => void; onDifficulty: (n: number) => void; onCommand: (command: WorldCommand) => void; onClose: () => void;
}) {
  const c = project.content!; const npc = project.npcDefinitions?.find(n => n.id === object.npcId);
  const actor = state.npcs?.find(n => n.objectId === object.id);
  const dialogue = c.dialogues.find(d => d.id === npc?.dialogueId);
  const node = dialogue?.nodes.find(n => n.id === state.dialogueNodeId && state.dialogueObjectId === object.id);
  const shop = c.shops.find(s => s.id === npc?.shopId);
  const recipes = c.recipes.filter(r => object.kind === 'forge' || npc?.recipeIds?.includes(r.id));
  const send = (cmd: WorldCommand) => onCommand({ ...cmd, targetId: object.id });
  return <section className="village-menu" aria-label="Разговор и услуги"><h3>{object.name}</h3><small>Разговор · игра на паузе</small>
    {npc?.personality && <p>{npc.personality}</p>}{actor?.activity && <small>{actor.activity}</small>}
    {node && <><blockquote>{node.text}</blockquote>{node.choices.filter(ch => ch.conditions.every(co => available(co,c,state))).map(ch => <button key={ch.id} onClick={() => send({action:'dialogueChoice',choiceId:ch.id})}>{ch.text}</button>)}</>}
    {object.kind === 'well' && <button onClick={() => send({action:'well'})}>Поднять находку из колодца</button>}
    {object.kind === 'mine' && <><p>{c.materials.find(m => m.id === c.mineMaterialId)?.name} · осталось {state.mineRemaining}</p><button disabled={state.mineRemaining <= 0} onClick={() => send({action:'mine'})}>Добыть руду</button></>}
    {shop && <details><summary>Купить материалы и снаряжение</summary>{shop.materials.map(offer => <button key={offer.id} disabled={state.gold < offer.price} onClick={() => send({action:'buyMaterial',itemId:offer.id})}>{c.materials.find(m => m.id === offer.id)?.name} · {offer.price} монет</button>)}{shop.items.map(stock => {
      const item = c.items.find(i => i.id === stock.id)!; const left = stock.quantity - (state.shopPurchases?.[`${shop.id}/${stock.id}`] ?? 0);
      return <button key={item.id} disabled={state.gold < item.price || left <= 0} onClick={() => send({action:'buyWeapon',itemId:item.id})}>{item.name} · {item.price} монет · осталось {left}</button>;
    })}</details>}
    {recipes.length > 0 && <details open><summary>{object.kind === 'forge' ? 'Работать у горна' : 'Заказать работу кузнецу'}</summary>{recipes.map(r => {
      const own = object.kind === 'forge'; const enough = r.inputs.every(part => (state.materials?.find(m => m.id === part.id)?.quantity ?? 0) >= part.quantity);
      return <div className="village-recipe" key={r.id}><strong>{r.name}</strong><p>{r.inputs.map(part => `${c.materials.find(m => m.id === part.id)?.name} ×${part.quantity} (есть ${state.materials?.find(m => m.id === part.id)?.quantity ?? 0})`).join(', ')}</p><small>{r.seconds} сек. · {own ? 'Своя работа, без оплаты' : `${r.gold} монет за работу`}</small><button disabled={!enough || !!state.craft || !own && state.gold < r.gold} onClick={() => send({action:'craft',recipeId:r.id,maker:own?'player':'npc'})}>{own ? 'Изготовить' : 'Заказать'}: {r.name}</button></div>;
    })}</details>}
    {object.kind === 'guard' && <><label>Противники <input aria-label="Количество врагов" type="number" min={1} max={8} value={count} onChange={e => onCount(Number(e.target.value))} /></label><label>Сложность <select aria-label="Сложность арены" value={difficulty} onChange={e => onDifficulty(Number(e.target.value))}><option value={1}>Лёгкая</option><option value={2}>Обычная</option><option value={3}>Сложная</option></select></label><button disabled={!state.equippedWeaponId || !!state.craft || !Number.isInteger(count) || count < 1 || count > 8} onClick={() => send({action:'arena',enemyCount:count,difficulty})}>Начать бой · награда {count*difficulty*10}</button>{!state.equippedWeaponId && <p>Сначала наденьте оружие из сумки.</p>}</>}
    <button onClick={onClose}>Закончить разговор</button>
  </section>;
}
