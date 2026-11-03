import { WorldGameplayPanel, WorldQuestJournal, type WorldCommand } from '../village/WorldGameplayPanel';
import { WorldInventoryPanel } from '../village/WorldInventoryPanel';
import { bindAdminNpc, loadAdminNpcs, loadVillageExample, prepareNpcPreview } from '../village/adminNpcCatalog';
import type { NpcDefinition } from '../../types/npc';
import { useEffect, useRef, useState, type ChangeEvent } from 'react';
import { VillageMap } from '../village/VillageMap';
import { NewMapForm } from '../village/NewMapForm';
import { VillageInventoryPanel } from '../village/VillageInventoryPanel';
import { NpcInspector } from '../village/NpcInspector';
import { VillageScenePanel } from '../village/VillageScenePanel';
import { collisionRadius, scenePoint } from '../village/sceneGeometry';
import { distance, downloadVillage, labels, villageApi, type Placement, type Point, type Preview, type VillageProject, type VillageWeapon, type VillageSkill } from '../village/villageApi';
import '../village/village.css';
import '../village/village-scene.css';

type Command = WorldCommand & { action: string; targetId?: string; itemId?: string; destination?: Point; enemyCount?: number; difficulty?: number };
const questText: Record<string, string> = { notStarted: 'Поговорить со стариком', accepted: 'Найти меч в колодце', found: 'Вернуть меч старику', completed: 'Меч возвращён · квест выполнен' };
export function VillageScenarioPage() {
  const [adminNpcs, setAdminNpcs] = useState<NpcDefinition[]>([]);
  const [npcCatalogError, setNpcCatalogError] = useState('');
  const [project, setProject] = useState<VillageProject | null>(null);
  const [preview, setPreview] = useState<Preview | null>(null);
  const [selected, setSelected] = useState<string | null>(null);
  const [tool, setTool] = useState('select');
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('Создайте карту или откройте свой проект.');
  const [busy, setBusy] = useState(false);
  const [creating, setCreating] = useState(true);
  const [sceneRevision, setSceneRevision] = useState(0);
  const [skills, setSkills] = useState<VillageSkill[]>([]);
  const [castAiming, setCastAiming] = useState(false);
  const [bagOpen, setBagOpen] = useState(false);
  const [weapons, setWeapons] = useState<VillageWeapon[]>([]);
  const [menu, setMenu] = useState<Placement | null>(null);
  const [count, setCount] = useState(2);
  const [difficulty, setDifficulty] = useState(1);
  const [debug, setDebug] = useState(false);
  const [snap, setSnap] = useState(false);
  const [snapStep, setSnapStep] = useState(1);
  const [grid, setGrid] = useState(false);
  const [names, setNames] = useState(false);
  const [brushRadius, setBrushRadius] = useState(.8);
  const [expanded, setExpanded] = useState(false);
  const [hidden, setHidden] = useState<Set<string>>(() => new Set());
  const [locked, setLocked] = useState<Set<string>>(() => new Set());
  const [dimensions, setDimensions] = useState({ width: 40, depth: 28 });
  const [undoCount, setUndoCount] = useState(0);
  const undo = useRef<VillageProject[]>([]);
  const redo = useRef<VillageProject[]>([]);
  useEffect(() => { if (project) setDimensions({ width: project.width, depth: project.depth }); }, [project?.width, project?.depth]);
  const [redoCount, setRedoCount] = useState(0);
  const input = useRef({ keys: new Set<string>(), aim: { x: 25, z: 14 }, attack: false, cast: false, skillId: 'test_projectile' });
  const commands = useRef<Command[]>([]);
  const live = useRef<Preview | null>(null);
  const interactionSerial = useRef(0);
  const pausedRef = useRef(false); pausedRef.current = !!menu || bagOpen;
  const errorRef = useRef(error); errorRef.current = error;
  const mounted = useRef(true);
  const importRef = useRef<HTMLInputElement>(null);
  const saveRef = useRef<HTMLInputElement>(null);
  const stageRef = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (preview && !menu && !bagOpen) stageRef.current?.querySelector<SVGSVGElement>('.village-map')?.focus();
  }, [preview?.id, menu, bagOpen]);
  useEffect(() => {
    mounted.current = true;
    void loadAdminNpcs().then(npcs => { if (mounted.current) setAdminNpcs(npcs); }).catch(e => { if (mounted.current) setNpcCatalogError(`Каталог NPC недоступен: ${String(e)}`); });
    return () => { mounted.current = false; if (live.current) void villageApi(`${live.current.id}/close`, {}).catch(() => {}); };
  }, []);
  useEffect(() => {
    const id = preview?.id;
    if (!id) return;
    let cancelled = false; let timer: ReturnType<typeof setTimeout>;
    const controller = new AbortController();
    async function tick() {
      if (cancelled) return;
      if (errorRef.current) { timer = setTimeout(() => { void tick(); }, 250); return; }
      const command = commands.current.shift();
      const paused = pausedRef.current || document.hidden;
      const payload = { x: 0, z: 0, aim: input.current.aim, skillId: input.current.skillId, attack: false, cast: !paused && input.current.cast, paused, ...command };
      input.current.attack = false; input.current.cast = false;
      try {
        const next = await villageApi<Preview>(`${id}/step`, payload, controller.signal);
        if (!cancelled) { live.current = next; setPreview(next); if (next.state.mode !== 'combat') setCastAiming(false); if (next.state.interactionSerial > interactionSerial.current) { interactionSerial.current = next.state.interactionSerial; const target = next.project.objects.find(o => o.id === next.state.interactionObjectId); if (target) { setBagOpen(false); setMenu(target); } } if ((command?.action === 'arena' && next.state.arenaActive) || command?.action === 'mine' || command?.action === 'craft' && next.state.craft) setMenu(null); }
      } catch (e) { if (!cancelled) setError(`Игра приостановлена: ${String(e)}`); }
      if (!cancelled) timer = setTimeout(() => { void tick(); }, 35);
    }
    void tick();
    return () => { cancelled = true; controller.abort(); clearTimeout(timer); input.current.keys.clear(); commands.current = []; };
  }, [preview?.id]);
  function edit(change: (p: VillageProject) => void) {
    if (!project || preview) return;
    const next = structuredClone(project); change(next);
    next.version = 3;
    undo.current.push(project); if (undo.current.length > 40) undo.current.shift();
    redo.current = []; setRedoCount(0);
    setUndoCount(undo.current.length); setProject(next); setError(''); setNotice('Есть изменения. «Сохранить проект» скачает файл карты.');
  }
  function undoEdit() {
    const previous = undo.current.pop();
    if (previous && project && !preview) { redo.current.push(project); setProject(previous); setUndoCount(undo.current.length); setRedoCount(redo.current.length); setNotice('Действие отменено.'); }
  }
  function redoEdit() {
    const next = redo.current.pop();
    if (next && project && !preview) { undo.current.push(project); setProject(next); setUndoCount(undo.current.length); setRedoCount(redo.current.length); setNotice('Действие повторено.'); }
  }
  function deleteObject() {
    if (!selected || locked.has(selected)) return;
    edit(p => { p.objects = p.objects.filter(o => o.id !== selected); }); setSelected(null);
  }
  function duplicateObject() {
    const source = project?.objects.find(o => o.id === selected); if (!source || locked.has(source.id)) return;
    const id = `${source.kind}-${crypto.randomUUID()}`;
    edit(p => { const copy = structuredClone(source); copy.id = id; copy.name += ' · копия'; copy.position = scenePoint({ x: copy.position.x + 1, z: copy.position.z + 1 }, p.width, p.depth, snap, snapStep); p.objects.push(copy); }); setSelected(id);
  }
  function placeObject(kind: string, point: Point) {
    const id = `${kind}-${crypto.randomUUID()}`;
    edit(p => { p.objects.push({ id, kind, name: labels[kind], position: scenePoint(point, p.width, p.depth, snap, snapStep), scale: 1, rotation: 0, renderLayer: kind === 'arena' ? -1 : 0, collisionRadius: kind === 'house' || kind === 'forge' ? 2.1 : kind === 'tree' ? 1 : null }); }); setSelected(id); setTool('select');
  }
  function toggleSet(setter: (value: Set<string> | ((previous: Set<string>) => Set<string>)) => void, id: string) { setter(previous => { const next = new Set(previous); if (next.has(id)) next.delete(id); else next.add(id); return next; }); }
  async function run(work: () => Promise<void>) {
    if (busy) return;
    setBusy(true); setError('');
    try { await work(); } catch (e) { if (mounted.current) setError(String(e)); }
    finally { if (mounted.current) setBusy(false); }
  }
  function openPreview(next: Preview) {
    if (!mounted.current) { void villageApi(`${next.id}/close`, {}); return; }
    interactionSerial.current = next.state.interactionSerial; live.current = next; setPreview(next); setCastAiming(false); setBagOpen(false); setCreating(false); setProject(next.project); if (next.project.content) { setSkills([]); setWeapons(next.project.content.items.filter(i => i.slot === 'Weapon').map(i => ({id:i.id,name:i.name,damage:i.damage,buyPrice:i.price,legacySourceId:null}))); } setMenu(null); input.current.keys.clear();
  }
  function stop() {
    const id = live.current?.id; live.current = null; setPreview(null); setCastAiming(false); setMenu(null); setBagOpen(false); setError(''); commands.current = [];
    if (id) void villageApi(`${id}/close`, {}).catch(() => {});
    setNotice('Режим редактирования. Игра не изменяла исходную карту.');
  }
  function pick(p: Point, id?: string) {
    if (preview) {
      const target = project?.objects.find(o => o.id === id && ['npc', 'elder', 'blacksmith', 'guard', 'well', 'mine', 'forge'].includes(o.kind));
      if (target) order('interact', target.id);
      return;
    }
    if (tool === 'spawn') edit(next => { next.spawn = p; });
    else if (tool.startsWith('place:')) placeObject(tool.slice(6), p);
    else setSelected(id ?? null);
  }
  const object = project?.objects.find(o => o.id === selected);
  const state = preview?.state;
  const actorPosition = (o: Placement) => state?.npcs?.find(n => n.objectId === o.id)?.position ?? o.position;
  const nearby = state && project ? project.objects.filter(o => ['npc', 'elder', 'blacksmith', 'guard', 'well', 'mine', 'forge'].includes(o.kind) && distance(actorPosition(o), state.player) <= 2.5).sort((a, b) => distance(actorPosition(a), state.player) - distance(actorPosition(b), state.player))[0] : undefined;
  function order(action: string, targetId?: string, destination?: Point) {
    commands.current = commands.current.filter(c => !['moveTo', 'attackTarget', 'interact', 'cancelOrder'].includes(c.action));
    if (commands.current.length < 8) commands.current.push({ action, targetId, destination });
  }
  function contextOrder(point: Point, id?: string) {
    if (!preview || !project) return;
    if (preview.state.mode === 'combat' && preview.state.enemies.some(e => e.id === id && e.hp > 0)) order('attackTarget', id);
    else if (project.objects.some(o => o.id === id && ['npc', 'elder', 'blacksmith', 'guard', 'well', 'mine', 'forge'].includes(o.kind))) order('interact', id);
    else order('moveTo', undefined, point);
  }
  function keys(code: string, down: boolean) { if (down && code === 'KeyQ' && preview?.state.mode === 'combat' && skills.some(s => s.key === 'Q')) setCastAiming(true); }
  useEffect(() => {
    if (!preview) return;
    function toggle(event: KeyboardEvent) {
      if (event.code !== 'KeyZ' || event.repeat || event.ctrlKey || event.altKey || event.metaKey || event.defaultPrevented) return;
      const target = event.target;
      if (target instanceof HTMLElement && (target.isContentEditable || ['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName))) return;
      event.preventDefault(); if (commands.current.length < 8) commands.current.push({ action: 'toggleCombat' });
    }
    window.addEventListener('keydown', toggle); return () => window.removeEventListener('keydown', toggle);
  }, [preview?.id]);
  function worldCommand(value: WorldCommand) { if (commands.current.length < 8) commands.current.push(value); }
  function closeMenu() { worldCommand({ action: 'closeDialogue' }); setMenu(null); }
  function command(action: string, itemId?: string) {
    if (commands.current.length < 8) commands.current.push({ action, itemId, targetId: menu?.id, enemyCount: count, difficulty });
  }
  async function importFile(event: ChangeEvent<HTMLInputElement>, game: boolean) {
    const file = event.target.files?.[0]; event.target.value = ''; if (!file) return;
    await run(async () => {
      if (file.size > 2 * 1024 * 1024) throw new Error('Файл больше 2 МБ.');
      const value: unknown = JSON.parse(await file.text());
      if (game) {
        const [definitions, abilities] = await Promise.all([villageApi<VillageWeapon[]>('weapons'), villageApi<VillageSkill[]>('skills')]); setWeapons(definitions); setSkills(abilities);
        const next = await villageApi<Preview>('load', value);
        const old = live.current?.id; if (old) void villageApi(`${old}/close`, {}).catch(() => {}); openPreview(next);
      } else {
        const checked = await villageApi<{ project: VillageProject }>('validate', value); const p = checked.project;
        if (project) { undo.current.push(project); setUndoCount(undo.current.length); }
        redo.current = []; setRedoCount(0); setHidden(new Set()); setLocked(new Set());
        setProject(p); setCreating(false); setSceneRevision(v => v + 1); setDimensions({ width: p.width, depth: p.depth }); setSelected(null); setNotice('Карта проверена C# службой и открыта.');
      }
    });
  }
  function replaceProject(next: VillageProject) {
    if (project) { undo.current.push(project); if (undo.current.length > 40) undo.current.shift(); }
    redo.current = []; setUndoCount(undo.current.length); setRedoCount(0);
    setProject(next); setDimensions({ width: next.width, depth: next.depth }); setCreating(false);
    setSceneRevision(v => v + 1);
    setSelected(null); setTool('select'); setHidden(new Set()); setLocked(new Set());
    setNotice('Карта готова. Выберите объект в библиотеке и поставьте на сцену. Для NPC назначьте роль в инспекторе.');
  }
  function resizeMap() {
    if (!project) return;
    const outside = (point: Point) => point.x >= dimensions.width - .4 || point.z >= dimensions.depth - .4;
    if (outside(project.spawn) || project.objects.some(o => outside(o.position)) || project.terrainStrokes?.some(s => s.points.some(outside))) {
      setError('За новыми границами остаются объекты, старт или штрихи. Перенесите их внутрь карты перед уменьшением.'); return;
    }
    edit(p => { const old = p.terrain; const w = p.width; p.terrain = Array.from({ length: dimensions.width * dimensions.depth }, (_, i) => i % dimensions.width < w && Math.floor(i / dimensions.width) < p.depth ? old[Math.floor(i / dimensions.width) * w + i % dimensions.width] : 'grass'); p.width = dimensions.width; p.depth = dimensions.depth; });
  }
  return <div className={`village-workspace ${expanded ? 'is-expanded' : ''}`}>
    <div className="village-heading"><div><span className="village-kicker">THE END · СЦЕНА И ИГРОВЫЕ ВЗАИМОДЕЙСТВИЯ</span><h2>{project?.name ?? 'Редактор сцены'}</h2><p>Свободная расстановка · библиотека → сцена → инспектор</p></div><span className={`village-badge ${preview ? 'playing' : ''}`}>{preview ? 'ИГРА · C# runtime' : 'СЦЕНА · EDIT'}</span><button onClick={() => setExpanded(v => !v)}>{expanded ? 'Свернуть редактор' : 'Развернуть редактор'}</button></div>
    <div className="village-toolbar">
      <button disabled={busy || !!preview} onClick={() => setCreating(true)}>Новая карта</button>
      <button disabled={!project || busy || creating} onClick={() => preview ? stop() : void run(async () => { if (project) { const [definitions, abilities] = await Promise.all([villageApi<VillageWeapon[]>('weapons'), villageApi<VillageSkill[]>('skills')]); setWeapons(definitions); setSkills(abilities); openPreview(await villageApi<Preview>('play', await prepareNpcPreview(project))); } })}>{preview ? '■ Стоп' : '▶ Играть'}</button>
      <button disabled={!project || busy || !!preview} onClick={() => void run(async () => { const checked = await villageApi<{ project: VillageProject; playIssues: string[] }>('validate', project); downloadVillage(checked.project, 'map.village.json'); setNotice(checked.playIssues.length ? `Черновик сохранён. Перед игрой: ${checked.playIssues.join(' ')}` : 'Карта проверена и передана браузеру для сохранения.'); })}>Сохранить проект</button>
      <button disabled={busy || !!preview} onClick={() => importRef.current?.click()}>Открыть проект</button>
      <button disabled={!preview || busy || state?.arenaActive} onClick={() => void run(async () => downloadVillage(await villageApi(`${preview?.id}/save`, {}), 'village.play.json'))}>Сохранить игру</button>
      <button disabled={busy} onClick={() => saveRef.current?.click()}>Загрузить игру</button>
      {!preview && <><button disabled={!undoCount} onClick={undoEdit}>↶ Отмена</button><button disabled={!redoCount} onClick={redoEdit}>↷ Повтор</button></>}
      <label><input type="checkbox" checked={debug} onChange={e => setDebug(e.target.checked)} /> Формы столкновений</label>
      <input ref={importRef} hidden type="file" accept=".json" aria-label="Открыть проект деревни" onChange={e => { void importFile(e, false); }} />
      <input ref={saveRef} hidden type="file" accept=".json" aria-label="Загрузить прохождение деревни" onChange={e => { void importFile(e, true); }} />
    </div>
    {error && <div className="village-error" role="alert">{error} <button onClick={() => { setError(''); }}>Закрыть</button></div>}
    {creating && <NewMapForm busy={busy} replacing={!!project} onCreate={options => void run(async () => replaceProject(await villageApi<VillageProject>('new', options)))} onExample={() => void run(async () => replaceProject(await loadVillageExample(await villageApi<VillageProject>('template'))))} onCancel={() => setCreating(false)} />}
    {project && !creating && <><div className="village-author-steps" hidden={!!preview}><span>1 · {project.width} × {project.depth} · <button onClick={() => document.querySelector<HTMLDetailsElement>('.village-map-settings')?.setAttribute('open', '')}>Размер карты</button></span><span>2 · Расставлено {project.objects.length} объектов</span><span>3 · Выберите NPC → назначьте роль</span><button disabled={busy} onClick={() => void run(async () => { const result = await villageApi<{ playIssues: string[] }>('validate', project); setNotice(result.playIssues.length ? `Перед запуском: ${result.playIssues.join(' ')}` : 'Карта готова к тестовому запуску.'); })}>Проверить карту</button></div><div className="village-editor-tools" hidden={!!preview}>
      {([['select', 'W · Перемещение'], ['rotate', 'E · Поворот'], ['scale', 'R · Масштаб'], ['pan', 'Камера']] as const).map(([value, label]) => <button key={value} className={tool === value ? 'is-selected' : ''} onClick={() => setTool(value)}>{label}</button>)}
      <label><input type="checkbox" checked={snap} onChange={e => setSnap(e.target.checked)} /> Привязка</label><select aria-label="Шаг привязки" value={snapStep} onChange={e => setSnapStep(Number(e.target.value))}><option value={.25}>0.25</option><option value={.5}>0.5</option><option value={1}>1</option></select>
      <label><input type="checkbox" checked={grid} onChange={e => setGrid(e.target.checked)} /> Сетка</label><label><input type="checkbox" checked={names} onChange={e => setNames(e.target.checked)} /> Подписи</label>
      <select aria-label="Кисть поверхности" value={tool.startsWith('terrain:') || tool === 'spawn' ? tool : ''} onChange={e => setTool(e.target.value || 'select')}><option value="">Поверхность / старт…</option><option value="terrain:grass">Кисть · трава</option><option value="terrain:path">Кисть · дорожка</option><option value="terrain:sand">Кисть · песок</option><option value="terrain:water">Кисть · вода</option><option value="spawn">Старт игрока</option></select>
      {tool.startsWith('terrain:') && <label>Радиус <input aria-label="Радиус кисти" type="number" min={.15} max={4} step={.1} value={brushRadius} onChange={e => setBrushRadius(Math.max(.15, Math.min(4, Number(e.target.value) || .15)))} /></label>}
    </div><div className={`village-body ${preview ? 'is-play' : 'is-edit'}`}>
      {!preview && <VillageScenePanel project={project} selected={selected} tool={tool} onSelect={id => { setSelected(id); setTool('select'); }} onTool={setTool} hidden={hidden} locked={locked} onHide={id => toggleSet(setHidden, id)} onLock={id => toggleSet(setLocked, id)} />}
      <div className="village-stage" ref={stageRef}>
        {state && <div className="village-hud"><span>{state.mode === 'combat' ? 'БОЕВОЙ РЕЖИМ' : 'ИССЛЕДОВАНИЕ'}</span><button onClick={() => command(state.mode === 'combat' ? 'leaveCombat' : 'enterCombat')}>{state.mode === 'combat' ? 'Убрать оружие' : 'Достать оружие'}</button><span>♥ {Math.ceil(state.hp)} / 100</span><span>◉ {state.gold} монет</span><span>{project.content ? `Защита ${project.content.items.find(i => i.id === state.equippedBodyId)?.armor ?? 0}%` : `Руда ${state.ore} · Зелья ${state.potions}`}</span><span>{weapons.find(w => w.id === state.equippedWeaponId)?.name ?? 'Оружие не надето'} · {weapons.find(w => w.id === state.equippedWeaponId)?.damage ?? 0}</span></div>}
        <VillageMap key={sceneRevision} project={project} state={state} selected={selected} tool={tool} debug={debug} snap={snap} snapStep={snapStep} grid={grid} names={names} brushRadius={brushRadius} hiddenIds={hidden} lockedIds={locked} onPick={pick} onPlace={placeObject} onTransform={next => edit(p => { p.objects = p.objects.map(o => o.id === next.id ? next : o); })} onStroke={stroke => edit(p => { p.terrainStrokes = [...(p.terrainStrokes ?? []), stroke]; })} onTool={setTool} onUndo={undoEdit} onRedo={redoEdit} onDelete={deleteObject} onDuplicate={duplicateObject} onAim={p => { input.current.aim = p; }} onOrder={contextOrder} castPreview={castAiming && state?.mode === 'combat' ? skills.find(s => s.key === 'Q') : undefined} onCast={point => { const skill = skills.find(s => s.key === 'Q'); if (skill) { input.current.aim = point; input.current.skillId = skill.id; input.current.cast = true; } setCastAiming(false); }} onCancelCast={() => setCastAiming(false)} onKeys={keys} onBlur={() => { input.current.keys.clear(); setCastAiming(false); }} />
        <div className="village-controls">{preview ? 'ПКМ — идти / приказ атаковать · ЛКМ по NPC — подойти и взаимодействовать · Z — достать / убрать оружие · Q — прицел · отпускание ЛКМ — снаряд · Esc / ПКМ — отмена' : 'Тяните объект мышью · ручки: размер и поворот · колесо: зум · средняя кнопка / Space: камера · F: фокус · Esc: отмена'}</div>
        {state && <div className="village-actions"><button disabled={!nearby || state.arenaActive} onClick={() => { if (nearby) order('interact', nearby.id); }}>{nearby ? `${nearby.name}` : 'Подойдите к персонажу или объекту'}</button><button onClick={() => { input.current.keys.clear(); closeMenu(); setBagOpen(true); }}>Сумка и экипировка</button><button onClick={() => order('cancelOrder')}>Отменить приказ</button><span>Меч {state.attackCooldown > 0 ? `${state.attackCooldown.toFixed(1)} c` : 'готов'} · Q {state.castCooldown > 0 ? `${state.castCooldown.toFixed(1)} c` : 'готов'}</span></div>}
        {state?.craft && <p className="village-quest">{project.content?.recipes.find(r => r.id === state.craft?.recipeId)?.name} · {Math.ceil(state.craft.remaining)} сек. Оставайтесь рядом с рабочим местом.</p>}
        <p className="village-message" role="status">{state?.message ?? notice}</p>
      </div>
      <aside className="village-inspector">
        {preview ? <><h3>Ваше прохождение</h3>{bagOpen && state && project.content && <WorldInventoryPanel content={project.content} state={state} onCommand={command} onClose={() => setBagOpen(false)} />}{bagOpen && state && !project.content && <VillageInventoryPanel state={state} weapons={weapons} onEquip={id => command('equip', id)} onUnequip={() => command('unequip')} onPotion={() => command('potion')} onClose={() => setBagOpen(false)} />}{project.content && state && <WorldQuestJournal content={project.content} state={state} />}{!project.content && project.objects.some(o => o.kind === 'elder') && <p className="village-quest">Меч из колодца<br /><strong>{questText[state?.quest ?? 'notStarted']}</strong></p>}
          {menu && project.content && state ? <WorldGameplayPanel project={project} state={state} object={menu} count={count} difficulty={difficulty} onCount={setCount} onDifficulty={setDifficulty} onCommand={worldCommand} onClose={closeMenu} /> : menu ? <div className="village-menu"><h3>{menu.name}</h3><small>Диалог · игра на паузе</small>{project.npcDefinitions?.find(n => n.id === menu.npcId)?.description && <p>{project.npcDefinitions.find(n => n.id === menu.npcId)!.description}</p>}{menu.dialogue && <p>«{menu.dialogue}»</p>}{menu.kind === 'npc' && !menu.dialogue && <p>Персонажу пока не назначена реплика.</p>}
            {menu.kind === 'elder' && <><p>«Мой меч оказался в старом колодце. Сможешь его достать?»</p><button onClick={() => command('quest')}>{state?.quest === 'found' ? 'Вернуть меч · получить 30 монет' : state?.quest === 'notStarted' ? 'Взять квест' : 'Поговорить'}</button></>}
            {menu.kind === 'well' && <><p>Загляните в колодец и найдите меч старика.</p><button onClick={() => command('well')}>Осмотреть колодец</button></>}
            {menu.kind === 'mine' && <><p>Железная жила · осталось {state?.mineRemaining}. У кузнеца из руды можно выковать меч.</p><button onClick={() => command('mine')}>Добыть 1 руду</button></>}
            {menu.kind === 'blacksmith' && <><p>Магазин и кузнечное дело</p><button onClick={() => command('buy')}>Купить зелье · 5 монет</button>{weapons.filter(w => w.buyPrice !== null).map(w => <button key={w.id} onClick={() => command('buyWeapon', w.id)}>Купить: {w.name} · {w.buyPrice} монет</button>)}<button disabled={state?.forgedSword} onClick={() => command('forge')}>Выковать меч · 3 руды + 10 монет</button></>}
            {menu.kind === 'guard' && <><p>«Готов испытать себя на арене?»</p><label>Противники <input aria-label="Количество врагов" type="number" min={1} max={8} value={count} onChange={e => setCount(Number(e.target.value))} /></label><label>Сложность <select aria-label="Сложность арены" value={difficulty} onChange={e => setDifficulty(Number(e.target.value))}><option value={1}>Лёгкая</option><option value={2}>Обычная</option><option value={3}>Сложная</option></select></label><button disabled={count < 1 || count > 8 || !Number.isInteger(count)} onClick={() => command('arena')}>Начать бой · {count * difficulty * 10} монет за победу</button></>}
            <button onClick={() => setMenu(null)}>Закончить разговор</button></div> : <p>Подойдите к размещённому NPC или объекту и откройте взаимодействие.</p>}
          {state?.arenaActive && <p className="village-quest">Бой на арене · осталось {state.enemies.filter(e => e.arena && e.hp > 0).length} врагов. Красный круг показывает готовящийся удар: выйдите из него.</p>}
          <small>Сохраняйте прохождение между боями. Стоп завершает тестовую сессию без изменения карты.</small></> : <>
          <h3>Инспектор</h3>
          {object ? <><p className="village-inspector-selection">{object.name}<small>{labels[object.kind]} · {object.id}</small></p><fieldset disabled={locked.has(object.id)} className="village-transform-fields"><label>Имя <input disabled={!!object.npcId} maxLength={80} value={object.name} onChange={e => edit(p => { p.objects.find(o => o.id === object.id)!.name = e.target.value; })} /></label>
            <div className="village-size">{(['x', 'z'] as const).map(axis => <label key={axis}>{axis.toUpperCase()} <input type="number" step={.01} value={object.position[axis]} onChange={e => edit(p => { p.objects.find(o => o.id === object.id)!.position[axis] = Number(e.target.value); })} /></label>)}</div>
            <div className="village-size"><label>Масштаб <input aria-label="Масштаб объекта" type="number" min={.25} max={4} step={.05} value={object.scale ?? 1} onChange={e => edit(p => { p.objects.find(o => o.id === object.id)!.scale = Number(e.target.value); })} /></label><label>Поворот ° <input aria-label="Поворот объекта" type="number" min={-360} max={360} step={1} value={object.rotation ?? 0} onChange={e => edit(p => { p.objects.find(o => o.id === object.id)!.rotation = Number(e.target.value); })} /></label></div>
            <label>Слой отрисовки <input aria-label="Слой отрисовки" type="number" min={-10} max={10} step={1} value={object.renderLayer ?? 0} onChange={e => edit(p => { p.objects.find(o => o.id === object.id)!.renderLayer = Number(e.target.value); })} /></label><small>Внутри слоя объекты упорядочены по положению основания.</small>
            {['house', 'forge', 'tree', 'well', 'mine'].includes(object.kind) && <><label>Радиус препятствия <input aria-label="Радиус препятствия" type="number" min={0} max={6} step={.1} value={collisionRadius(object)} onChange={e => edit(p => { p.objects.find(o => o.id === object.id)!.collisionRadius = Number(e.target.value); })} /></label><small>Независим от размера рисунка. 0 — без препятствия.</small></>}
            <NpcInspector object={object} project={project} catalogue={adminNpcs} catalogueError={npcCatalogError} onRefresh={() => { void loadAdminNpcs().then(npcs => { setAdminNpcs(npcs); setNpcCatalogError(''); }).catch(e => setNpcCatalogError(String(e))); }} onBind={id => edit(p => { if (!id) { p.objects.find(o => o.id === object.id)!.npcId = null; } else { const npc = adminNpcs.find(n => n.id === id); if (npc) bindAdminNpc(p, object, npc); } })} onChange={next => edit(p => { p.objects = p.objects.map(o => o.id === next.id ? next : o); })} />
            <div className="village-object-actions"><button onClick={duplicateObject}>Дублировать</button><button onClick={deleteObject}>Удалить</button></div></fieldset></> : <p>Выберите объект в сцене или списке. Перетаскивайте его за изображение; ручки по углам меняют размер, круглая ручка — поворот.</p>}
          <details className="village-map-settings"><summary>Параметры карты</summary><label>Название <input value={project.name} maxLength={100} onChange={e => edit(p => { p.name = e.target.value; })} /></label>
          <div className="village-size"><label>Ширина <input type="number" min={24} max={96} value={dimensions.width} onChange={e => setDimensions(d => ({ ...d, width: Number(e.target.value) }))} /></label><label>Высота <input type="number" min={24} max={96} value={dimensions.depth} onChange={e => setDimensions(d => ({ ...d, depth: Number(e.target.value) }))} /></label></div>
          <button disabled={!Number.isInteger(dimensions.width) || !Number.isInteger(dimensions.depth) || dimensions.width < 24 || dimensions.width > 96 || dimensions.depth < 24 || dimensions.depth > 96} onClick={resizeMap}>Применить размер</button>
          </details>
          <p className="village-help">Состав карты выбираете вы. Поставьте NPC, выберите его и назначьте роль. Незавершённые связи можно сохранить в черновике; перед игрой C# подскажет, что исправить.</p>
        </>}
      </aside>
    </div></>}
    <p className="village-footnote">Редактор локальной сцены · прототип игровых взаимодействий. Чиби и часть окружения из Asset Composer; графика колодца/шахты и боевые эффекты пока условные. Файлы проекта и прохождения сохраняются отдельно.</p>
  </div>;
}
