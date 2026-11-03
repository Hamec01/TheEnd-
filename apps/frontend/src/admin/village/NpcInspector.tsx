import { npcKinds, type Placement, type VillageProject } from './villageApi';
import { hasNpcVisual } from './adminNpcCatalog';
import type { NpcDefinition } from '../../types/npc';

const roles: Record<string, string> = { npc: 'Собеседник', elder: 'Квестодатель · меч из колодца', blacksmith: 'Кузнец · магазин и ковка', guard: 'Страж · запуск арены', enemy: 'Враг' };
export function NpcInspector({ object, project, onChange, catalogue, catalogueError, onRefresh, onBind }: { object: Placement; project: VillageProject; onChange: (next: Placement) => void; catalogue: NpcDefinition[]; catalogueError: string; onRefresh: () => void; onBind: (id: string) => void }) {
  if (!npcKinds.includes(object.kind)) return null;
  return <section className="village-npc-fields" aria-label="Назначение NPC"><h3>Назначение NPC</h3>
    <label>Персонаж из админки<select value={object.npcId ?? ''} onChange={e => onBind(e.target.value)}><option value="">Без записи · локальный NPC</option>{catalogue.map(npc => <option key={npc.id} value={npc.id} disabled={!hasNpcVisual(npc)}>{npc.name}{hasNpcVisual(npc) ? '' : ' · нужны спрайты RIGHT/LEFT и active'}</option>)}</select></label>
    <button type="button" onClick={onRefresh}>Обновить каталог NPC</button><a href="/admin/npcs" target="_blank" rel="noreferrer">Открыть «Персонажи»</a>
    {catalogueError && <p role="alert">{catalogueError}</p>}
    {object.npcId && <small>Имя, описание и спрайты берутся из админки при запуске. Роль в этой сцене задаётся ниже; полный перенос диалогов, квестов и боевых характеристик ещё не подключён.</small>}
    <label>Роль NPC<select value={object.kind} onChange={e => onChange({ ...object, kind: e.target.value, collisionRadius: 0, questTargetId: null, arenaId: null })}>{Object.entries(roles).map(([value, name]) => <option key={value} value={value}>{name}</option>)}</select></label>
    <label>Внешность NPC<select value={object.appearance ?? (object.kind === 'elder' ? 'elder' : object.kind === 'guard' || object.kind === 'enemy' ? object.kind : 'hero')} onChange={e => onChange({ ...object, appearance: e.target.value })}><option value="hero">Чиби · житель</option><option value="elder">Старик</option><option value="guard">Чиби · со щитом</option><option value="enemy">Чиби · противник</option></select></label>
    {object.kind !== 'enemy' && <label>Реплика при встрече<textarea maxLength={2000} rows={3} value={object.dialogue ?? ''} onChange={e => onChange({ ...object, dialogue: e.target.value })} placeholder="Что скажет этот персонаж?" /></label>}
    {object.kind === 'elder' && <><label>Цель квеста · колодец<select value={object.questTargetId ?? ''} onChange={e => onChange({ ...object, questTargetId: e.target.value || null })}><option value="">Выберите колодец на карте…</option>{project.objects.filter(o => o.kind === 'well').map(o => <option key={o.id} value={o.id}>{o.name} · {o.id.slice(-6)}</option>)}</select></label><small>Пока один готовый сценарий квеста: найти меч в выбранном колодце и вернуть за 30 монет. Редактор произвольных заданий ещё не подключён.</small></>}
    {object.kind === 'guard' && <label>Арена стража<select value={object.arenaId ?? ''} onChange={e => onChange({ ...object, arenaId: e.target.value || null })}><option value="">Выберите площадку на карте…</option>{project.objects.filter(o => o.kind === 'arena').map(o => <option key={o.id} value={o.id}>{o.name} · {o.id.slice(-6)}</option>)}</select></label>}
    {object.kind === 'blacksmith' && <small>Тестовый магазин продаёт меч и зелье; ковка добавляет меч в сумку. Ассортимент и рецепты будут переработаны отдельно.</small>}
    {object.kind === 'enemy' && <small>В тестовом режиме преследует героя и атакует вблизи.</small>}
  </section>;
}
