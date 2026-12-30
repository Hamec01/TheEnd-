import { useEffect, useState } from 'react';
import { foundation } from '../../engine/foundationClient';
import starter from '../../engine/arenaStarter.json';
import type { ArenaDefinition, AttackProfile, CharacterDefinition, EditOperation, GameplayDiagnostics, GameplaySettings, ItemDefinition, ProjectDocument, QuestDefinition, QuestObjective, SkillDefinition } from '../../engine/generated/foundation';

type Tab = 'characters' | 'skills' | 'items' | 'arenas' | 'quests' | 'player';
const TABS: Record<Tab, string> = { characters: 'Персонажи', skills: 'Умения', items: 'Предметы', arenas: 'Арены', quests: 'Квесты', player: 'Игрок' };
const op = (type: EditOperation['type'], extra: Partial<EditOperation>): EditOperation => ({ type, name: null, width: null, depth: null, assetId: null, ...extra });
const newId = (prefix: string) => `${prefix}_${crypto.randomUUID().slice(0, 8)}`;
const ROLE: Record<CharacterDefinition['role'], string> = { player: 'Игрок', ally: 'Союзник', neutral: 'Мирный', hostile: 'Враг' };
const SHAPE: Record<SkillDefinition['shape'], string> = { projectile: 'Снаряд (скиллшот)', area: 'Область с задержкой', cone: 'Конус перед собой', dash: 'Рывок', leap: 'Прыжок с ударом сверху', bash: 'Удар щитом', double: 'Двойной удар оружием', spin: 'Круговой удар оружием', lunge: 'Выпад с оружием', slam: 'Удар в землю', heal: 'Исцеление', passive: 'Пассивное' };
const OBJECTIVE: Record<QuestObjective['type'], string> = { talk: 'Поговорить', defeat: 'Победить', winArena: 'Победить на арене', collect: 'Собрать предмет',
  deliver: 'Принести предмет', useItem: 'Использовать предмет', payGold: 'Заплатить', enterZone: 'Войти в зону', inspect: 'Осмотреть объект',
  kill: 'Убить', choice: 'Сделать выбор', reachMarker: 'Дойти до точки', discoverZone: 'Открыть зону', interact: 'Взаимодействовать', escort: 'Сопроводить (пока не работает)' };
const ATTACK: AttackProfile = { damage: 10, range: 1.5, arcDegrees: 90, windupMs: 300, activeMs: 120, recoveryMs: 300 };

export type MapPlacementRequest = { marker: 'arena' | 'spawn' | 'npc' | 'enemy'; definitionId: string | null; name: string; kind: 'object' | 'npc' | 'spawn'; size: number };

/** Game definitions authored through forms. C# validates references at Publish and executes them in Play. */
export function GameContentPanel({ project, onEdit, onPlace }: {
  project: ProjectDocument; onEdit: (operations: EditOperation[]) => Promise<void>; onPlace: (request: MapPlacementRequest) => Promise<void>;
}) {
  const [tab, setTab] = useState<Tab>('characters');
  const [selected, setSelected] = useState('');
  const [diagnostics, setDiagnostics] = useState<GameplayDiagnostics | null>(null);
  useEffect(() => { foundation.diagnostics(project.id).then(setDiagnostics).catch(() => setDiagnostics(null)); }, [project.id, project.revision]);
  const lists = { characters: project.characters ?? [], skills: project.skills ?? [], items: project.items ?? [], arenas: project.arenas ?? [], quests: project.quests ?? [] };

  async function loadStarter() {
    const operations: EditOperation[] = [
      ...starter.skills.filter(s => !lists.skills.some(x => x.id === s.id)).map(skill => op('skill.upsert', { skill: skill as SkillDefinition })),
      ...starter.items.filter(s => !lists.items.some(x => x.id === s.id)).map(item => op('item.upsert', { item: item as ItemDefinition })),
      ...starter.characters.filter(s => !lists.characters.some(x => x.id === s.id)).map(character => op('character.upsert', { character: character as CharacterDefinition })),
      ...starter.arenas.filter(s => !lists.arenas.some(x => x.id === s.id)).map(arena => op('arena.upsert', { arena: arena as ArenaDefinition })),
      ...starter.quests.filter(s => !lists.quests.some(x => x.id === s.id)).map(quest => op('quest.upsert', { quest: quest as QuestDefinition })),
    ];
    if (!project.gameplay) operations.push(op('gameplay.set', { gameplay: starter.gameplay as GameplaySettings }));
    if (operations.length) await onEdit(operations);
  }

  return <details open>
    <summary>Игровой контент · бой, арены, квесты</summary>
    <p style={{ margin: '6px 0' }}>Определения хранятся в проекте; на карту их ставят как NPC/арену/точку появления. Правила боя и квестов исполняет C#.</p>
    <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
      <button type="button" onClick={() => void loadStarter()}>Добавить пример: арена + умения + квест</button>
    </div>
    {diagnostics && (diagnostics.errors.length > 0 || diagnostics.warnings.length > 0) && <div role="status" style={{ marginTop: 8, padding: 8, border: '1px solid #b45309', borderRadius: 6 }}>
      <strong>Перед Play нужно исправить: {diagnostics.errors.length}</strong>
      <ul style={{ margin: '4px 0', paddingLeft: 18 }}>{diagnostics.errors.slice(0, 8).map(d => <li key={d.path + d.message}>{d.message}</li>)}
        {diagnostics.warnings.slice(0, 3).map(d => <li key={d.path + d.message} style={{ color: '#fbbf24' }}>{d.message}</li>)}</ul>
    </div>}
    {diagnostics && diagnostics.errors.length === 0 && (project.characters?.length ?? 0) > 0 && <p style={{ color: '#4ade80' }}>Контент согласован: можно запускать Play.</p>}
    <div style={{ display: 'flex', gap: 4, flexWrap: 'wrap', marginTop: 8 }}>
      {(Object.keys(TABS) as Tab[]).map(item => <button type="button" key={item} aria-pressed={tab === item} onClick={() => { setTab(item); setSelected(''); }}
        style={{ borderColor: tab === item ? '#f59e0b' : undefined }}>{TABS[item]}{item !== 'player' ? ` · ${lists[item].length}` : ''}</button>)}
    </div>
    {tab !== 'player' && <div style={{ display: 'flex', gap: 4, flexWrap: 'wrap', margin: '8px 0' }}>
      {lists[tab].map(item => <button type="button" key={item.id} aria-pressed={selected === item.id} onClick={() => setSelected(item.id)}
        style={{ borderColor: selected === item.id ? '#22c55e' : undefined }}>{item.name}</button>)}
      <button type="button" onClick={() => setSelected('new')}>＋ Новый</button>
    </div>}
    {tab === 'characters' && selected && <CharacterForm key={selected + project.revision} project={project} value={lists.characters.find(c => c.id === selected)} onEdit={onEdit} onPlace={onPlace} onSaved={setSelected} />}
    {tab === 'skills' && selected && <SkillForm key={selected + project.revision} value={lists.skills.find(c => c.id === selected)} onEdit={onEdit} onSaved={setSelected} />}
    {tab === 'items' && selected && <ItemForm key={selected + project.revision} value={lists.items.find(c => c.id === selected)} onEdit={onEdit} onSaved={setSelected} />}
    {tab === 'arenas' && selected && <ArenaForm key={selected + project.revision} project={project} value={lists.arenas.find(c => c.id === selected)} onEdit={onEdit} onPlace={onPlace} onSaved={setSelected} />}
    {tab === 'quests' && selected && <QuestForm key={selected + project.revision} project={project} value={lists.quests.find(c => c.id === selected)} onEdit={onEdit} onSaved={setSelected} />}
    {tab === 'player' && <PlayerForm key={project.revision} project={project} onEdit={onEdit} onPlace={onPlace} />}
  </details>;
}

const box = { display: 'grid', gap: 6, padding: 8, border: '1px solid #52616b', borderRadius: 6 } as const;
function Num({ label, value, onChange, step = 1, min = 0 }: { label: string; value: number; onChange: (v: number) => void; step?: number; min?: number }) {
  return <label>{label} <input type="number" step={step} min={min} value={value} onChange={e => onChange(Number(e.target.value))} style={{ width: 90 }} /></label>;
}
function Text({ label, value, onChange, area }: { label: string; value: string; onChange: (v: string) => void; area?: boolean }) {
  return <label style={{ display: 'grid', gap: 2 }}>{label}{area ? <textarea rows={2} maxLength={2000} value={value} onChange={e => onChange(e.target.value)} /> : <input maxLength={120} value={value} onChange={e => onChange(e.target.value)} />}</label>;
}
function Pick({ label, value, options, onChange, empty }: { label: string; value: string; options: { id: string; name: string }[]; onChange: (v: string) => void; empty?: string }) {
  return <label>{label} <select value={value} onChange={e => onChange(e.target.value)}>{empty !== undefined && <option value="">{empty}</option>}{options.map(o => <option key={o.id} value={o.id}>{o.name}</option>)}</select></label>;
}
function Many({ label, values, options, onChange, limit }: { label: string; values: string[]; options: { id: string; name: string }[]; onChange: (v: string[]) => void; limit?: number }) {
  return <fieldset style={{ padding: 6 }}><legend>{label}</legend>
    {values.map((id, i) => <span key={i} style={{ marginRight: 6 }}>{options.find(o => o.id === id)?.name ?? id}<button type="button" onClick={() => onChange(values.filter((_, j) => j !== i))}>×</button></span>)}
    {(limit === undefined || values.length < limit) && <select value="" onChange={e => { if (e.target.value) onChange([...values, e.target.value]); }}><option value="">＋ добавить…</option>{options.map(o => <option key={o.id} value={o.id}>{o.name}</option>)}</select>}
  </fieldset>;
}
function AttackFields({ value, onChange }: { value: AttackProfile; onChange: (v: AttackProfile) => void }) {
  const set = (patch: Partial<AttackProfile>) => onChange({ ...value, ...patch });
  return <fieldset style={{ padding: 6, display: 'flex', gap: 8, flexWrap: 'wrap' }}><legend>Обычная атака</legend>
    <Num label="Урон" value={value.damage} onChange={damage => set({ damage })} /><Num label="Дальность, м" step={.1} min={.1} value={value.range} onChange={range => set({ range })} />
    <Num label="Сектор, °" value={value.arcDegrees} min={1} onChange={arcDegrees => set({ arcDegrees })} /><Num label="Замах, мс" value={value.windupMs} onChange={windupMs => set({ windupMs })} />
    <Num label="Удар, мс" value={value.activeMs} min={1} onChange={activeMs => set({ activeMs })} /><Num label="Восстановление, мс" value={value.recoveryMs} onChange={recoveryMs => set({ recoveryMs })} />
  </fieldset>;
}
function Actions({ id, removeType, onEdit, save, onSaved }: { id?: string; removeType: EditOperation['type']; onEdit: (o: EditOperation[]) => Promise<void>; save: () => EditOperation; onSaved: (id: string) => void }) {
  const [error, setError] = useState('');
  const run = (action: () => Promise<void>) => { setError(''); action().catch(e => setError(e instanceof Error ? e.message : String(e))); };
  return <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
    <button type="button" onClick={() => run(async () => { const operation = save(); await onEdit([operation]); onSaved(String((operation.item ?? operation.character ?? operation.skill ?? operation.arena ?? operation.quest)?.id ?? '')); })}>Сохранить</button>
    {id && <button type="button" onClick={() => run(async () => { await onEdit([op(removeType, { definitionId: id })]); onSaved(''); })}>Удалить</button>}
    {error && <span role="alert" style={{ color: '#f87171' }}>{error}</span>}
  </div>;
}

function CharacterForm({ project, value, onEdit, onPlace, onSaved }: { project: ProjectDocument; value?: CharacterDefinition; onEdit: (o: EditOperation[]) => Promise<void>; onPlace: (r: MapPlacementRequest) => Promise<void>; onSaved: (id: string) => void }) {
  const [c, setC] = useState<CharacterDefinition>(value ?? { id: newId('char'), name: 'Новый персонаж', role: 'hostile', maxHp: 50, armor: 0, moveSpeed: 3, aggroRadius: 8, attack: ATTACK, rewardGold: 0, rewardXp: 0, lootItemIds: [], skillIds: [] });
  const set = (patch: Partial<CharacterDefinition>) => setC(current => ({ ...current, ...patch }));
  const images = (project.composerImports ?? []).map(i => ({ id: i.atlasAssetId, name: i.sourceAssetId }));
  return <section style={box}>
    <Text label="Имя" value={c.name} onChange={name => set({ name })} />
    <Pick label="Роль" value={c.role} options={Object.entries(ROLE).map(([id, name]) => ({ id, name }))} onChange={role => set({ role: role as CharacterDefinition['role'] })} />
    <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
      <Num label="Здоровье" value={c.maxHp} min={1} onChange={maxHp => set({ maxHp })} /><Num label="Броня" value={c.armor} onChange={armor => set({ armor })} />
      <Num label="Скорость, м/с" step={.1} min={.1} value={c.moveSpeed} onChange={moveSpeed => set({ moveSpeed })} /><Num label="Агрессия, м" value={c.aggroRadius} onChange={aggroRadius => set({ aggroRadius })} />
      <Num label="Золото за победу" value={c.rewardGold} onChange={rewardGold => set({ rewardGold })} /><Num label="Опыт" value={c.rewardXp} onChange={rewardXp => set({ rewardXp })} />
    </div>
    <AttackFields value={c.attack} onChange={attack => set({ attack })} />
    <Pick label="Оружие" value={c.weaponItemId ?? ''} empty="Без оружия (обычная атака)" options={(project.items ?? []).filter(i => i.kind === 'weapon')} onChange={v => set({ weaponItemId: v || undefined })} />
    <Many label={c.role === 'player' ? 'Умения (Q W E R по порядку)' : 'Умения'} limit={4} values={c.skillIds ?? []} options={project.skills ?? []} onChange={skillIds => set({ skillIds })} />
    <Many label="Добыча" values={c.lootItemIds ?? []} options={project.items ?? []} onChange={lootItemIds => set({ lootItemIds })} />
    <label><input type="checkbox" checked={c.motionSet === 'chibi-adult'} onChange={e => set({ motionSet: e.target.checked ? 'chibi-adult' : undefined })} /> Анимированный чиби Composer (idle / ходьба / удар / умения / смерть)</label>
    {c.motionSet && <label>Оттенок <input type="color" value={c.tint ?? '#ffffff'} onChange={e => set({ tint: e.target.value === '#ffffff' ? undefined : e.target.value })} /></label>}
    <Pick label="Внешность (ассет Composer)" value={c.assetId ?? ''} empty="Как у NPC на карте / токен" options={images} onChange={v => set({ assetId: v || undefined })} />
    <Text label="Реплика без квеста" area value={c.dialogue ?? ''} onChange={v => set({ dialogue: v || undefined })} />
    <Actions id={value?.id} removeType="character.remove" onEdit={onEdit} onSaved={onSaved} save={() => op('character.upsert', { character: c })} />
    {value && c.role !== 'player' && <button type="button" onClick={() => void onPlace({ marker: c.role === 'hostile' ? 'enemy' : 'npc', definitionId: c.id, name: c.name, kind: 'npc', size: 2 })}>Поставить на карту в выбранную точку</button>}
  </section>;
}

function SkillForm({ value, onEdit, onSaved }: { value?: SkillDefinition; onEdit: (o: EditOperation[]) => Promise<void>; onSaved: (id: string) => void }) {
  const [s, setS] = useState<SkillDefinition>(value ?? { id: newId('skill'), name: 'Новое умение', shape: 'projectile', damage: 20, range: 8, radius: .4, speed: 14, windupMs: 150, delayMs: 0, cooldownMs: 4000 });
  const set = (patch: Partial<SkillDefinition>) => setS(current => ({ ...current, ...patch }));
  const [vfx, setVfx] = useState<{ id: string; name: string }[]>([]);
  useEffect(() => { foundation.library().then(index => setVfx(index.entries.filter(e => e.category === 'vfx'))).catch(() => setVfx([])); }, []);
  return <section style={box}>
    <Text label="Название" value={s.name} onChange={name => set({ name })} />
    <Pick label="Форма" value={s.shape} options={Object.entries(SHAPE).map(([id, name]) => ({ id, name }))} onChange={shape => set({ shape: shape as SkillDefinition['shape'] })} />
    <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
      <Num label="Урон" value={s.damage} onChange={damage => set({ damage })} /><Num label="Дальность, м" step={.5} min={.5} value={s.range} onChange={range => set({ range })} />
      <Num label="Радиус, м" step={.1} min={.1} value={s.radius} onChange={radius => set({ radius })} />
      {s.shape === 'projectile' && <Num label="Скорость, м/с" min={.1} value={s.speed} onChange={speed => set({ speed })} />}
      {s.shape === 'cone' && <Num label="Сектор, °" min={1} value={s.arcDegrees ?? 90} onChange={arcDegrees => set({ arcDegrees })} />}
      <Num label="Подготовка, мс" value={s.windupMs} onChange={windupMs => set({ windupMs })} />
      {s.shape === 'area' && <Num label="Задержка удара, мс" value={s.delayMs} onChange={delayMs => set({ delayMs })} />}
      <Num label="Перезарядка, мс" value={s.cooldownMs} onChange={cooldownMs => set({ cooldownMs })} />
    </div>
    {s.shape === 'projectile' && <label><input type="checkbox" checked={s.pierce ?? false} onChange={e => set({ pierce: e.target.checked })} /> Пробивает насквозь</label>}
    <Pick label="Анимация (пак эффектов)" value={s.vfxEntryId ?? ''} empty="Без анимации" options={vfx} onChange={v => set({ vfxEntryId: v || undefined })} />
    <Pick label="Анимация попадания" value={s.impactVfxEntryId ?? ''} empty="Как основная" options={vfx} onChange={v => set({ impactVfxEntryId: v || undefined })} />
    {s.vfxEntryId && <img src={foundation.libraryThumbnailUrl(s.vfxEntryId)} alt="" style={{ maxWidth: '100%', height: 48, objectFit: 'contain', background: '#0d1217' }} />}
    <Text label="Описание" area value={s.description ?? ''} onChange={v => set({ description: v || undefined })} />
    <Actions id={value?.id} removeType="skill.remove" onEdit={onEdit} onSaved={onSaved} save={() => op('skill.upsert', { skill: s })} />
  </section>;
}

function ItemForm({ value, onEdit, onSaved }: { value?: ItemDefinition; onEdit: (o: EditOperation[]) => Promise<void>; onSaved: (id: string) => void }) {
  const [i, setI] = useState<ItemDefinition>(value ?? { id: newId('item'), name: 'Новый предмет', kind: 'weapon', price: 10, attack: ATTACK });
  const set = (patch: Partial<ItemDefinition>) => setI(current => ({ ...current, ...patch }));
  const kinds = { weapon: 'Оружие', armor: 'Броня', consumable: 'Расходник', quest: 'Квестовый', material: 'Материал' };
  return <section style={box}>
    <Text label="Название" value={i.name} onChange={name => set({ name })} />
    <Pick label="Тип" value={i.kind} options={Object.entries(kinds).map(([id, name]) => ({ id, name }))} onChange={kind => set({ kind: kind as ItemDefinition['kind'], attack: kind === 'weapon' ? i.attack ?? ATTACK : undefined })} />
    <Num label="Цена" value={i.price} onChange={price => set({ price })} />
    {i.kind === 'weapon' && <AttackFields value={i.attack ?? ATTACK} onChange={attack => set({ attack })} />}
    {i.kind === 'armor' && <Num label="Броня" value={i.armor ?? 0} onChange={armor => set({ armor })} />}
    {i.kind === 'consumable' && <Num label="Лечение" value={i.heal ?? 0} onChange={heal => set({ heal })} />}
    <Text label="Описание" area value={i.description ?? ''} onChange={v => set({ description: v || undefined })} />
    <Actions id={value?.id} removeType="item.remove" onEdit={onEdit} onSaved={onSaved} save={() => op('item.upsert', { item: i })} />
  </section>;
}

function ArenaForm({ project, value, onEdit, onPlace, onSaved }: { project: ProjectDocument; value?: ArenaDefinition; onEdit: (o: EditOperation[]) => Promise<void>; onPlace: (r: MapPlacementRequest) => Promise<void>; onSaved: (id: string) => void }) {
  const enemies = (project.characters ?? []).filter(c => c.role === 'hostile');
  const [a, setA] = useState<ArenaDefinition>(value ?? { id: newId('arena'), name: 'Новая арена', radius: 10, waves: [{ characterId: enemies[0]?.id ?? '', count: 2 }], rewardGold: 50, rewardXp: 30, rewardItemIds: [] });
  const set = (patch: Partial<ArenaDefinition>) => setA(current => ({ ...current, ...patch }));
  return <section style={box}>
    <Text label="Название" value={a.name} onChange={name => set({ name })} />
    <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}><Num label="Радиус, м" min={2} value={a.radius} onChange={radius => set({ radius })} />
      <Num label="Золото" value={a.rewardGold} onChange={rewardGold => set({ rewardGold })} /><Num label="Опыт" value={a.rewardXp} onChange={rewardXp => set({ rewardXp })} /></div>
    <fieldset style={{ padding: 6 }}><legend>Волны</legend>
      {a.waves.map((wave, index) => <div key={index} style={{ display: 'flex', gap: 6, alignItems: 'center' }}>
        <span>{index + 1}.</span>
        <Pick label="" value={wave.characterId} options={enemies} empty="Выберите врага" onChange={characterId => set({ waves: a.waves.map((w, j) => j === index ? { ...w, characterId } : w) })} />
        <Num label="×" min={1} value={wave.count} onChange={count => set({ waves: a.waves.map((w, j) => j === index ? { ...w, count: Math.max(1, Math.round(count)) } : w) })} />
        {a.waves.length > 1 && <button type="button" onClick={() => set({ waves: a.waves.filter((_, j) => j !== index) })}>×</button>}
      </div>)}
      <button type="button" onClick={() => set({ waves: [...a.waves, { characterId: enemies[0]?.id ?? '', count: 2 }] })}>＋ Волна</button>
    </fieldset>
    <Many label="Награда предметами" values={a.rewardItemIds ?? []} options={project.items ?? []} onChange={rewardItemIds => set({ rewardItemIds })} />
    <Actions id={value?.id} removeType="arena.remove" onEdit={onEdit} onSaved={onSaved} save={() => op('arena.upsert', { arena: a })} />
    {value && <button type="button" onClick={() => void onPlace({ marker: 'arena', definitionId: a.id, name: a.name, kind: 'object', size: Math.min(8, a.radius) })}>Поставить арену в выбранную точку</button>}
  </section>;
}

function QuestForm({ project, value, onEdit, onSaved }: { project: ProjectDocument; value?: QuestDefinition; onEdit: (o: EditOperation[]) => Promise<void>; onSaved: (id: string) => void }) {
  const characters = project.characters ?? [];
  const [q, setQ] = useState<QuestDefinition>(value ?? { id: newId('quest'), name: 'Новый квест', giverCharacterId: characters.find(c => c.role !== 'hostile' && c.role !== 'player')?.id ?? '',
    offerText: 'Помоги мне.', progressText: 'Ты ещё не закончил.', completeText: 'Спасибо!', objectives: [], rewardGold: 50, rewardXp: 20, rewardItemIds: [] });
  const set = (patch: Partial<QuestDefinition>) => setQ(current => ({ ...current, ...patch }));
  const targets = (type: QuestObjective['type']) => type === 'winArena' ? project.arenas ?? [] : type === 'collect' ? project.items ?? [] : type === 'defeat' ? characters.filter(c => c.role === 'hostile') : characters.filter(c => c.role !== 'hostile');
  return <section style={box}>
    <Text label="Название" value={q.name} onChange={name => set({ name })} />
    <Pick label="Квестодатель" value={q.giverCharacterId} empty="Выберите персонажа" options={characters.filter(c => c.role !== 'hostile' && c.role !== 'player')} onChange={giverCharacterId => set({ giverCharacterId })} />
    <Text label="Предложение" area value={q.offerText} onChange={offerText => set({ offerText })} />
    <Text label="Пока не выполнено" area value={q.progressText} onChange={progressText => set({ progressText })} />
    <Text label="Завершение" area value={q.completeText} onChange={completeText => set({ completeText })} />
    <fieldset style={{ padding: 6 }}><legend>Цели по порядку</legend>
      {(q.objectives ?? []).map((o, index) => <div key={o.id} style={{ display: 'flex', gap: 6, flexWrap: 'wrap', alignItems: 'center', marginBottom: 4 }}>
        <span>{index + 1}.</span>
        <Pick label="" value={o.type} options={Object.entries(OBJECTIVE).map(([id, name]) => ({ id, name }))} onChange={type => set({ objectives: (q.objectives ?? []).map((x, j) => j === index ? { ...x, type: type as QuestObjective['type'], targetId: '' } : x) })} />
        <Pick label="" value={o.targetId} empty="цель…" options={targets(o.type)} onChange={targetId => set({ objectives: (q.objectives ?? []).map((x, j) => j === index ? { ...x, targetId } : x) })} />
        <Num label="×" min={1} value={o.count} onChange={count => set({ objectives: (q.objectives ?? []).map((x, j) => j === index ? { ...x, count: Math.max(1, Math.round(count)) } : x) })} />
        <input placeholder="Текст цели" maxLength={500} value={o.text} onChange={e => set({ objectives: (q.objectives ?? []).map((x, j) => j === index ? { ...x, text: e.target.value } : x) })} />
        <button type="button" onClick={() => set({ objectives: (q.objectives ?? []).filter((_, j) => j !== index) })}>×</button>
      </div>)}
      <button type="button" onClick={() => set({ objectives: [...(q.objectives ?? []), { id: newId('obj'), type: 'defeat', targetId: '', count: 1, text: '' }] })}>＋ Цель</button>
    </fieldset>
    <div style={{ display: 'flex', gap: 8 }}><Num label="Золото" value={q.rewardGold} onChange={rewardGold => set({ rewardGold })} /><Num label="Опыт" value={q.rewardXp} onChange={rewardXp => set({ rewardXp })} /></div>
    <Many label="Награда предметами" values={q.rewardItemIds ?? []} options={project.items ?? []} onChange={rewardItemIds => set({ rewardItemIds })} />
    <label><input type="checkbox" checked={q.repeatable ?? false} onChange={e => set({ repeatable: e.target.checked })} /> Повторяемый</label>
    <Actions id={value?.id} removeType="quest.remove" onEdit={onEdit} onSaved={onSaved} save={() => op('quest.upsert', { quest: q })} />
  </section>;
}

function PlayerForm({ project, onEdit, onPlace }: { project: ProjectDocument; onEdit: (o: EditOperation[]) => Promise<void>; onPlace: (r: MapPlacementRequest) => Promise<void> }) {
  const heroes = (project.characters ?? []).filter(c => c.role === 'player');
  const [g, setG] = useState<GameplaySettings>(project.gameplay ?? { playerCharacterId: heroes[0]?.id ?? '', startingGold: 0, startingItemIds: [] });
  const [error, setError] = useState('');
  return <section style={box}>
    <Pick label="Герой" value={g.playerCharacterId} empty="Встроенный герой" options={heroes} onChange={playerCharacterId => setG({ ...g, playerCharacterId })} />
    <Num label="Стартовое золото" value={g.startingGold} onChange={startingGold => setG({ ...g, startingGold })} />
    <Many label="Стартовые предметы (оружие и броня надеваются)" values={g.startingItemIds ?? []} options={project.items ?? []} onChange={startingItemIds => setG({ ...g, startingItemIds })} />
    <div style={{ display: 'flex', gap: 6 }}>
      <button type="button" disabled={!g.playerCharacterId} onClick={() => { setError(''); onEdit([op('gameplay.set', { gameplay: g })]).catch(e => setError(String(e instanceof Error ? e.message : e))); }}>Сохранить</button>
      <button type="button" onClick={() => void onPlace({ marker: 'spawn', definitionId: null, name: 'Точка появления', kind: 'spawn', size: 2 })}>Поставить точку появления</button>
    </div>
    {error && <p role="alert" style={{ color: '#f87171' }}>{error}</p>}
  </section>;
}
