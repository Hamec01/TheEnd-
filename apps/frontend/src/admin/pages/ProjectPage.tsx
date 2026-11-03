import { useCallback, useEffect, useRef, useState } from 'react';
import { notifyNativeStartup, subscribeEditorStartup, type EditorLoading, foundation, FoundationError, notifyNativePreload, notifyNativeFocus, notifyNativeProject, notifyNativeSelection, notifyNativeTool, subscribeNativeCancel, subscribeNativePick, subscribeNativeProjectChanged, subscribeNativeSelection } from '../../engine/foundationClient';
import { AssetLibraryPanel } from '../components/AssetLibraryPanel';
import { GameContentPanel, type MapPlacementRequest } from '../components/GameContentPanel';
import { PlayPanel } from '../components/PlayPanel';
import { ComposerProjectPanel } from '../components/ComposerProjectPanel';
import { PlacementInspector } from '../components/PlacementInspector';
import type { AssetRef, ContentPackage, EditOperation, GameSave, LibraryEntry, ProjectListEntry, ProjectSnapshot, WorldPlacement } from '../../engine/generated/foundation';

type PlacementBrush = { assetId: string; prefabId: string; kind: 'object' | 'npc'; name: string; width: number; height: number };

const PAGE_PARAMS = new URLSearchParams(typeof window === 'undefined' ? '' : window.location.search);
/** Inside the native C# shell this page is only the temporary "Content" dock panel. */
const CONTENT_PANEL = PAGE_PARAMS.get('panel') === 'content';
const SHELL_PROJECT = PAGE_PARAMS.get('project');

export function ProjectPage() {
  const [loading, setLoading] = useState<EditorLoading>({ stage: 'Загрузка проекта', completed: 0, total: 0, ready: false });
  const reportLoading = useCallback((state: EditorLoading) => {
    if (CONTENT_PANEL) { setLoading({ ...state, ready: true }); return; }
    const native = notifyNativeStartup(state);
    setLoading({ ...state, ready: native ? false : state.ready });
  }, []);
  useEffect(() => subscribeEditorStartup(() => setLoading(current => ({ ...current, ready: true })), () => {
    setLoading({ stage: 'Повторная загрузка спрайтов', completed: 0, total: 0, ready: false });
    window.dispatchEvent(new Event('theend:preparation-retry'));
  }), []);
  const [connection, setConnection] = useState('Подключение…');
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [busy, setBusy] = useState(false);
  const [projects, setProjects] = useState<ProjectListEntry[]>([]);
  const [saves, setSaves] = useState<GameSave[]>([]);
  const [snapshot, setSnapshot] = useState<ProjectSnapshot | null>(null);
  const [name, setName] = useState('Новый мир');
  const [width, setWidth] = useState(64);
  const [depth, setDepth] = useState(64);
  const [published, setPublished] = useState<ContentPackage | null>(null);
  const [session, setSession] = useState<GameSave | null>(null);
  const [saveId, setSaveId] = useState('');
  const [packageId, setPackageId] = useState('');
  const [objectAsset, setObjectAsset] = useState<AssetRef | null>(null);
  const [objectX, setObjectX] = useState(0);
  const [objectZ, setObjectZ] = useState(0);
  const [objectWidth, setObjectWidth] = useState(4);
  const [objectHeight, setObjectHeight] = useState(4);
  const [objectRotation, setObjectRotation] = useState(0);
  const [objectKind, setObjectKind] = useState<'object' | 'npc' | 'spawn'>('object');
  const [objectName, setObjectName] = useState('');
  const [objectLayer, setObjectLayer] = useState(0);
  const [objectVisible, setObjectVisible] = useState(true);
  const [objectLocked, setObjectLocked] = useState(false);
  const [objectGroup, setObjectGroup] = useState('');
  const [selectedObject, setSelectedObject] = useState('');
  const [mapTool, setMapTool] = useState<'select' | 'terrain' | 'place'>('select');
  const [placementBrush, setPlacementBrush] = useState<PlacementBrush | null>(null);
  const [terrainMaterial, setTerrainMaterial] = useState<'grass' | 'dirt' | 'sand' | 'water' | 'road' | 'erase'>('grass');
  const [terrainRadius, setTerrainRadius] = useState(2);
  const [objectSnap, setObjectSnap] = useState(0);
  const [rotationSnap, setRotationSnap] = useState(15);
  const [hasMapPick, setHasMapPick] = useState(false);
  type Mode = 'map' | 'object' | 'content' | 'play' | 'project';
  const [mode, setMode] = useState<Mode>('map');
  const vis = (m: Mode) => (mode === m ? undefined : { display: 'none' as const });
  const [lawPreview, setLawPreview] = useState('');
  const projectSectionRef = useRef<HTMLFieldSetElement>(null);
  const terrainSectionRef = useRef<HTMLFieldSetElement>(null);
  const objectSectionRef = useRef<HTMLFieldSetElement>(null);
  const snapshotRef = useRef<ProjectSnapshot | null>(null);
  const placementBrushRef = useRef<PlacementBrush | null>(null);
  const placementQueue = useRef(Promise.resolve());
  const placementIntent = useRef(0);
  useEffect(() => subscribeNativePick((x, z) => {
    setObjectX(Number(x.toFixed(3))); setObjectZ(Number(z.toFixed(3))); setHasMapPick(true);
    if (placementBrushRef.current) placementQueue.current = placementQueue.current.then(() => stampPlacement(x, z)).catch(error => setError(error instanceof Error ? error.message : String(error)));
  }), []);
  useEffect(() => subscribeNativeSelection(id => { setSelectedObject(id); if (id) setMode('object'); }), []);
  useEffect(() => subscribeNativeCancel(() => { selectPlacementBrush(null); }), []);
  useEffect(() => { notifyNativeSelection(selectedObject); }, [selectedObject]);
  const p = snapshot?.project;
  const groups = [...new Set((p?.placements ?? []).map(item => item.groupId).filter((value): value is string => Boolean(value)))].sort();
  const layers = [...new Set((p?.placements ?? []).map(item => item.layer ?? 0))].sort((a, b) => b - a);
  const groupMembers = (p?.placements ?? []).filter(item => item.groupId === objectGroup);
  const selectedPlacement = p?.placements?.find(item => item.id === selectedObject);
  const show = useCallback((s: ProjectSnapshot) => {
    const opened = snapshotRef.current?.project.id !== s.project.id;
    snapshotRef.current = s;
    setSnapshot(s); setName(s.project.name); setWidth(s.project.spaces[0].width); setDepth(s.project.spaces[0].depth);
    setSelectedObject(current => s.project.placements?.some(item => item.id === current) ? current : '');
    notifyNativeProject(s.project.id);
    if (opened) {
      localStorage.setItem('theend.last-project', s.project.id);
      // Editing never waits for the sprite library: textures stream in on worker threads.
      reportLoading({ stage: 'Готово', completed: 0, total: 0, ready: true });
    }
  }, [reportLoading]);
  function selectPlacementBrush(brush: PlacementBrush | null) {
    if (!brush) { placementIntent.current++; window.dispatchEvent(new Event('theend:placement-cancel')); }
    placementBrushRef.current = brush; setPlacementBrush(brush); setMapTool(brush ? 'place' : 'select'); setSelectedObject('');
    if (brush) setNotice(`${brush.name} выбран. Ставьте объект левыми кликами по карте${brush.kind === 'npc' ? '; NPC будет поставлен один раз.' : '.'}`);
  }
  async function stampPlacement(x: number, z: number) {
    const current = snapshotRef.current; const brush = placementBrushRef.current;
    if (!current || !brush) return;
    const placement: WorldPlacement = { id: `object-${crypto.randomUUID()}`, assetId: brush.assetId, prefabId: brush.prefabId,
      spaceId: current.project.spaces[0].id, x, z, width: brush.width, height: brush.height, rotation: 0,
      kind: brush.kind, name: brush.name, layer: 0, visible: true, locked: false };
    const response = await foundation.edit({ protocolVersion: 1, commandId: `cmd-${crypto.randomUUID()}`, projectId: current.project.id,
      expectedRevision: current.project.revision, type: 'editor.batch', operations: [{ type: 'object.place', name: null, width: null, depth: null, assetId: null, placement }] });
    if (!response.result.accepted) throw new Error(response.result.diagnostics.map(item => item.message).join('\n'));
    show(response.snapshot); setSelectedObject(placement.id);
    if (brush.kind === 'npc') { selectPlacementBrush(null); notifyNativeFocus(placement.id); }
    else setNotice(`${brush.name} поставлен. Кликайте дальше или нажмите «Закончить размещение».`);
  }
  useEffect(() => subscribeNativeProjectChanged((projectId) => {
    void foundation.open(projectId).then(show).catch(error => setError(error instanceof Error ? error.message : String(error)));
  }), [show]);
  useEffect(() => { notifyNativeTool(mapTool, terrainMaterial, terrainRadius, objectSnap, rotationSnap); }, [mapTool, terrainMaterial, terrainRadius, objectSnap, rotationSnap]);
  useEffect(() => {
    const placement = snapshot?.project.placements?.find(item => item.id === selectedObject);
    if (!placement) return;
    setObjectX(placement.x); setObjectZ(placement.z); setObjectWidth(placement.width); setObjectHeight(placement.height); setObjectRotation(placement.rotation);
    setObjectKind(placement.kind ?? 'object'); setObjectName(placement.name ?? ''); setObjectLayer(placement.layer ?? 0); setObjectVisible(placement.visible ?? true); setObjectLocked(placement.locked ?? false); setObjectGroup(placement.groupId ?? '');
  }, [selectedObject, snapshot]);
  async function run(action: () => Promise<void>) {
    setBusy(true); setError(''); setNotice('');
    try { await action(); setConnection('C# редактор подключён'); }
    catch (e) { setError(e instanceof FoundationError ? `${e.message} (${e.code})` : e instanceof Error ? e.message : 'Ошибка операции'); }
    finally { setBusy(false); }
  }
  async function connect() {
    const handshake = await foundation.handshake();
    if (!handshake.capabilities.includes('editor.batch')) throw new Error('Редактор не поддерживает изменение проекта.');
    const [list, saved] = await Promise.all([foundation.list(), foundation.listSaves()]);
    setProjects(list); setSaves(saved); setConnection('C# редактор подключён');
  }
  useEffect(() => {
    let active = true;
    void foundation.handshake().then(async h => {
      if (!h.capabilities.includes('editor.batch')) throw new Error('Неподдерживаемая версия редактора.');
      const [list, saved] = await Promise.all([foundation.list(), foundation.listSaves()]);
      if (active) {
        setProjects(list); setSaves(saved); setConnection('C# редактор подключён');
        const last = localStorage.getItem('theend.last-project');
        const selected = list.find(item => item.id === SHELL_PROJECT) ?? list.find(item => item.id === last) ?? list[0];
        reportLoading({ stage: 'Загрузка проекта', completed: 0, total: 0, ready: false });
        const opened = selected ? await foundation.open(selected.id) : await foundation.create({ name: 'Новый мир', width: 64, depth: 64 });
        if (active) show(opened);
      }
    }).catch(e => { if (active) { setConnection('Нет связи'); setError(String(e.message)); reportLoading({ stage: 'Ошибка загрузки проекта', completed: 0, total: 0, ready: false, error: String(e.message) }); } });
    return () => { active = false; };
  }, []);
  async function edit(type: 'editor.batch' | 'editor.undo' | 'editor.redo', operations: EditOperation[]) {
    if (!p) return;
    const response = await foundation.edit({ protocolVersion: 1, commandId: `cmd-${crypto.randomUUID()}`, projectId: p.id, expectedRevision: p.revision, type, operations });
    if (!response.result.accepted) throw new Error(response.result.diagnostics.map(d => `${d.message} (${d.code})`).join('\n'));
    show(response.snapshot); setProjects(await foundation.list()); setNotice('Изменения сохранены в C# проекте.');
  }
  async function updatePlacements(items: WorldPlacement[], changes: Partial<WorldPlacement>) {
    if (items.length === 0) return;
    await edit('editor.batch', items.map(placement => ({ type: 'object.transform', name: null, width: null, depth: null, assetId: null, placement: { ...placement, ...changes } })));
  }
  async function placeGameplay(request: MapPlacementRequest) {
    const current = snapshotRef.current; if (!current) return;
    const space = current.project.spaces[0];
    const x = hasMapPick ? objectX : space.width / 2, z = hasMapPick ? objectZ : space.depth / 2;
    const asset = await foundation.markerAsset(current.project.id, request.marker);
    const placement: WorldPlacement = { id: `object-${crypto.randomUUID()}`, assetId: asset.id, spaceId: space.id, x, z, width: request.size, height: request.size,
      rotation: 0, kind: request.kind, name: request.name, layer: request.kind === 'object' ? -1 : 0, visible: true, locked: false };
    if (request.definitionId) placement.overrides = { links: { definitionId: request.definitionId },
      ...(request.kind === 'npc' ? { interaction: { enabled: true, action: 'talk' as const, prompt: 'Поговорить', radius: 2 } } : {}) };
    await edit('editor.batch', [{ type: 'object.place', name: null, width: null, depth: null, assetId: null, placement }]);
    setSelectedObject(placement.id); notifyNativeFocus(placement.id);
    setNotice(`${request.name} поставлен${hasMapPick ? ' в выбранную точку' : ' в центр карты (кликните по карте, чтобы выбрать точку)'}.`);
  }
  async function chooseLibrary(entry: LibraryEntry) {
    const current = snapshotRef.current; if (!current) return;
    try {
      setError('');
      const { asset, physics } = await foundation.libraryAsset(current.project.id, entry.id);
      const prefabId = `prefab-lib-${entry.id}`.slice(0, 100);
      const existing = current.project.prefabs?.find(item => item.id === prefabId);
      const width = entry.worldWidth, height = entry.worldWidth * entry.aspect;
      if (existing?.components.graphics?.assetId !== asset.id) {
        // Shared prefab: physics from the pack (trunk/foundation radius), art replaceable later for every instance.
        const prefab = { id: prefabId, name: existing?.name ?? entry.name, kind: existing?.kind ?? 'object', components: {
          ...(existing?.components ?? {}), graphics: { assetId: asset.id, defaultClip: '', autoplay: false },
          // World law: lawful footprint (foundation / trunk / rock body); walkable ground cover gets none.
          ...(existing?.components.physics ? {} : physics ? { physics } : {}),
        } };
        const response = await foundation.edit({ protocolVersion: 1, commandId: `cmd-${crypto.randomUUID()}`, projectId: current.project.id,
          expectedRevision: current.project.revision, type: 'editor.batch', operations: [{ type: 'prefab.upsert', name: null, width: null, depth: null, assetId: null, prefab }] });
        if (!response.result.accepted) throw new Error(response.result.diagnostics.map(item => item.message).join('\n'));
        show(response.snapshot);
      }
      selectPlacementBrush({ assetId: asset.id, prefabId, kind: 'object', name: entry.name, width, height });
    } catch (e) { setError(e instanceof Error ? e.message : String(e)); }
  }
  function focusPlacement(id: string) { selectPlacementBrush(null); setSelectedObject(id); if (id) notifyNativeFocus(id); }
  function placementDraft(previous: WorldPlacement | undefined, assetId: string): WorldPlacement {
    const next: WorldPlacement = { ...previous, id: previous?.id ?? `object-${crypto.randomUUID()}`, assetId, spaceId: p!.spaces[0].id,
      x: objectX, z: objectZ, width: objectWidth, height: objectHeight, rotation: objectRotation, kind: objectKind,
      layer: objectLayer, visible: objectVisible, locked: objectLocked };
    if (objectName) next.name = objectName; else delete next.name;
    if (objectGroup) next.groupId = objectGroup; else delete next.groupId;
    return next;
  }
  if (CONTENT_PANEL) return <section style={{ padding: 8 }}>
    <style>{`.admin-sidebar{display:none!important}.admin-header{display:none!important}.admin-shell{display:block!important;padding:0!important}.admin-content{padding:0!important}`}</style>
    {error && <p role="alert" style={{ color: '#f87171', whiteSpace: 'pre-wrap' }}>{error}</p>}
    {notice && <p role="status">{notice}</p>}
    {p ? <GameContentPanel project={p} onEdit={operations => run(() => edit('editor.batch', operations))} onPlace={request => run(() => placeGameplay(request))} /> : <p>{connection}</p>}
  </section>;
  return <section style={{ maxWidth: 960, padding: 20 }}>
    {!loading.ready && <div role="dialog" aria-modal="true" aria-label="Загрузка редактора" style={{ position: 'fixed', inset: 0, zIndex: 100000, background: '#121b1d', color: '#fff', display: 'grid', placeContent: 'center', padding: 30 }}>
      <h1 style={{ color: '#e4b454' }}>THE END</h1><h2>{loading.error ? 'Ошибка загрузки' : loading.stage}</h2>
      <progress aria-label="Загрузка спрайтов" value={loading.total ? loading.completed : undefined} max={Math.max(1, loading.total)} style={{ width: '100%' }} />
      <p>{loading.error ?? (loading.total ? `Готово: ${loading.completed} из ${loading.total}` : 'Подготовка редактора…')}</p>
      <p>Редактирование станет доступно после завершения загрузки.</p>
      {loading.error && <button onClick={() => { setLoading({ stage: 'Повторная загрузка', completed: 0, total: 0, ready: false }); window.dispatchEvent(new Event('theend:preparation-retry')); if (!snapshotRef.current) window.location.reload(); }}>Повторить загрузку</button>}
    </div>}
    {new URLSearchParams(window.location.search).get('nativeHost') === '1' && <style>{`.admin-sidebar{display:none!important}.admin-shell{display:block!important;width:100%!important;padding:0!important}.admin-main{display:block!important;height:100%;width:100%;min-width:0}.admin-header{display:none!important}.admin-content{padding:0!important;height:100%;box-sizing:border-box}.admin-content section{max-width:100%!important;padding:12px!important}`}</style>}
    {p && <header style={{ position: 'sticky', top: 0, zIndex: 30, background: '#16130f', borderBottom: '1px solid #4b3d28', padding: '8px 0', display: 'grid', gap: 8 }}>
      <div style={{ display: 'flex', gap: 6, alignItems: 'center', flexWrap: 'wrap' }}>
        <strong style={{ fontSize: 16, color: '#e4b454', marginRight: 'auto' }} title={p.id}>{p.name}</strong>
        <button title="Отменить (одно действие)" disabled={busy || !snapshot?.canUndo} onClick={() => void run(() => edit('editor.undo', []))}>↶ Отменить</button>
        <button title="Повторить" disabled={busy || !snapshot?.canRedo} onClick={() => void run(() => edit('editor.redo', []))}>↷</button>
        <button disabled={busy} onClick={() => void run(async () => { show(await foundation.save(p.id, p.revision)); setNotice('Проект сохранён.'); })}>💾 Сохранить</button>
        <button style={{ borderColor: '#22c55e' }} onClick={() => setMode('play')}>▶ Играть</button>
      </div>
      <nav aria-label="Режимы редактора" style={{ display: 'grid', gridTemplateColumns: 'repeat(5, 1fr)', gap: 4 }}>
        {([['map', '🗺 Карта'], ['object', `🧩 Объект${selectedPlacement ? ' •' : ''}`], ['content', '⚔ Контент'], ['play', '▶ Игра'], ['project', '⚙ Проект']] as [Mode, string][]).map(([m, label]) =>
          <button key={m} aria-pressed={mode === m} onClick={() => setMode(m)} style={{ minHeight: 40, fontWeight: mode === m ? 700 : 400, borderColor: mode === m ? '#f59e0b' : undefined, background: mode === m ? '#3a2c17' : undefined }}>{label}</button>)}
      </nav>
      <small style={{ opacity: .75 }}>{connection} · r{p.revision} · объектов {p.placements?.length ?? 0}</small>
    </header>}
    {!p && <p role="status">{connection}</p>}
    {error && <p role="alert" style={{ color: '#f87171', whiteSpace: 'pre-wrap' }}>{error}</p>}
    {notice && <p role="status">{notice}</p>}
    {p && <div style={vis('play')}><PlayPanel project={p} onError={setError} /></div>}
    {p && <div style={vis('content')}><GameContentPanel project={p} onEdit={operations => run(() => edit('editor.batch', operations))} onPlace={request => run(() => placeGameplay(request))} /></div>}
    <fieldset ref={projectSectionRef} disabled={busy} style={{ display: 'grid', gap: 12, scrollMarginTop: 72, ...vis('project') }}>
      <legend>Файл проекта</legend>
      <button onClick={() => void run(connect)}>Проверить подключение / обновить список</button>
      <label>Открыть проект <select aria-label="Открыть проект" value={p?.id ?? ''} onChange={e => { const id = e.target.value; if (id) void run(async () => { show(await foundation.open(id)); setPublished(null); }); }}>
        <option value="">Выберите проект</option>{projects.map(project => <option key={project.id} value={project.id}>{project.name} · r{project.revision}</option>)}
      </select></label>
      <label>Название <input value={name} maxLength={120} onChange={e => setName(e.target.value)} /></label>
      <label>Ширина, м <input type="number" min={1} max={1000000} value={width} onChange={e => setWidth(Number(e.target.value))} /></label>
      <label>Глубина, м <input type="number" min={1} max={1000000} value={depth} onChange={e => setDepth(Number(e.target.value))} /></label>
      <button onClick={() => void run(async () => { show(await foundation.create({ name, width, depth })); setProjects(await foundation.list()); setPublished(null); setNotice('Создан пустой проект.'); })}>Создать новый проект</button>
      {p && <>
        <p>ID: {p.id} · ревизия {p.revision}</p>
        <button onClick={() => void run(() => edit('editor.batch', [
          { type: 'project.rename', name, width: null, depth: null, assetId: null },
          { type: 'world.resize', name: null, width, depth, assetId: null },
        ]))}>Применить название и размеры</button>
        <div style={{ display: 'flex', gap: 12, flexWrap: 'wrap' }}>
          <button disabled={!snapshot?.canUndo} onClick={() => void run(() => edit('editor.undo', []))}>Отменить</button>
          <button disabled={!snapshot?.canRedo} onClick={() => void run(() => edit('editor.redo', []))}>Повторить</button>
          <button onClick={() => void run(async () => { show(await foundation.save(p.id, p.revision)); setNotice('Проект сохранён.'); })}>Сохранить проект</button>
          <button onClick={() => void run(async () => { show(await foundation.open(p.id)); setNotice('Открыта актуальная ревизия.'); })}>Открыть заново</button>
        </div>
        <label>Подложка PNG/JPEG (до 64 МБ) <input type="file" accept="image/png,image/jpeg" onChange={e => {
          const file = e.target.files?.[0]; e.target.value = '';
          if (file) void run(async () => { const asset = await foundation.reference(p.id, file); await edit('editor.batch', [{ type: 'world.reference', name: null, width: null, depth: null, assetId: asset.id }]); });
        }} /></label>
        {p.spaces[0].referenceAssetId && <figure><img src={foundation.referenceUrl(p.id, p.revision)} alt="Подложка карты" style={{ maxWidth: '100%', maxHeight: 360, objectFit: 'contain' }} /><figcaption>Подложка сохранена вместе с проектом; масштабирование карты пока не выполняется.</figcaption></figure>}
        <fieldset style={{ display: 'grid', gap: 6, padding: 8, border: '1px solid #b45309', borderRadius: 6 }}>
          <legend>Закон мира: размеры и коллизии</legend>
          <small>Объекты из паков Composer получают законный размер (1 м = 100 ед. Composer, чиби 2.22 м) и коллайдер у основания: фундамент, ствол, камень. Позиции сохраняются, всё отменяется одним «Отменить».</small>
          <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
            <button onClick={() => void run(async () => setLawPreview((await foundation.worldLaw(p.id, p.revision, false)).message))}>Проверить</button>
            <button onClick={() => void run(async () => { const result = await foundation.worldLaw(p.id, p.revision, true); setLawPreview('Применено. ' + result.message); show(await foundation.open(p.id)); })}>Привести мир к закону</button>
          </div>
          {lawPreview && <small role="status">{lawPreview}</small>}
        </fieldset>
        <button onClick={() => void run(async () => { const pkg = await foundation.publish(p.id, p.revision); setPublished(pkg); setNotice('Опубликован неизменяемый пакет.'); })}>Опубликовать пакет</button>
      </>}
    </fieldset>
    {p && <fieldset ref={terrainSectionRef} disabled={busy} style={{ display: 'grid', gap: 10, marginTop: 12, scrollMarginTop: 72, ...vis('map') }}>
      <legend>Поверхность мира</legend>
      <div style={{ display: 'flex', gap: 8 }}><button aria-pressed={mapTool === 'select'} onClick={() => selectPlacementBrush(null)}>Выбор объектов</button><button aria-pressed={mapTool === 'terrain'} onClick={() => { selectPlacementBrush(null); setMapTool('terrain'); }}>Кисть земли</button></div>
      <label>Материал <select value={terrainMaterial} onChange={e => setTerrainMaterial(e.target.value as typeof terrainMaterial)}>
        <option value="grass">Трава</option><option value="dirt">Земля</option><option value="sand">Песок</option><option value="water">Вода</option><option value="road">Дорога</option><option value="erase">Ластик</option>
      </select></label>
      <label>Радиус кисти, м <input type="number" min="0.1" max="1000" step="0.1" value={terrainRadius} onChange={e => setTerrainRadius(Math.max(.1, Number(e.target.value) || .1))} /></label>
      <p>Мазков: {p.terrainStrokes?.length ?? 0}. Включите кисть и проведите левой кнопкой по нативной карте. Один жест сохраняется одной C# командой и отменяется одной кнопкой «Отменить».</p>
    </fieldset>}
    {p && <fieldset ref={objectSectionRef} disabled={busy} style={{ display: 'grid', gap: 10, marginTop: 12, scrollMarginTop: 72, ...(mode === 'map' || mode === 'object' ? {} : { display: 'none' }) }}>
      <legend>{mode === 'map' ? 'Поставить на карту' : 'Выбранный объект'}</legend>
      <div style={{ display: mode === 'map' ? 'grid' : 'none', gap: 10 }}>
      {placementBrush && <div style={{ display: 'flex', gap: 8, alignItems: 'center', padding: 10, border: '2px solid #22c55e', borderRadius: 6 }}>
        <strong>На курсоре: {placementBrush.name}</strong><span>{placementBrush.kind === 'npc' ? 'один NPC' : 'можно ставить многократно'}</span>
        <button type="button" onClick={() => selectPlacementBrush(null)}>Закончить размещение</button>
      </div>}
      <details><summary>Подсказки и привязка к сетке</summary>
      <p style={{ margin: 0, padding: 10, border: '1px solid #f59e0b', borderRadius: 6 }}><strong>Как добавить:</strong> выберите категорию и ассет в библиотеке ниже, затем ставьте его левыми кликами по карте. Объекты остаются на курсоре для многократной постановки; NPC ставится один раз.</p>
      <p>Кликните placement на canvas: перетаскивание двигает его, угловой цветной маркер меняет размер, розовый маркер поворачивает. Один жест — один Undo.</p>
      <label>Привязка позиции и размера, м (0 — свободно) <input type="number" min="0" max="1000" step="0.1" value={objectSnap} onChange={e => setObjectSnap(Math.max(0, Number(e.target.value) || 0))} /></label>
      <label>Привязка поворота, ° (0 — свободно) <input type="number" min="0" max="180" step="1" value={rotationSnap} onChange={e => setRotationSnap(Math.max(0, Number(e.target.value) || 0))} /></label>
      </details>
      <AssetLibraryPanel busy={busy} onChoose={chooseLibrary} />
      <ComposerProjectPanel snapshot={snapshot!} onError={setError} onImported={async (next, asset, receipt, label, source, selectForPlacement, prepareOnly) => {
        const intent = selectForPlacement ? ++placementIntent.current : placementIntent.current;
        const prefabId = `prefab-${receipt.id}`;
        const existingPrefab = next.project.prefabs?.find(item => item.id === prefabId);
        const previousClip = existingPrefab?.components.graphics?.defaultClip;
        const clip = receipt.clips.find(item => item.name === previousClip)?.name
          ?? receipt.clips.find(item => item.name.toLocaleLowerCase() === 'idle')?.name
          ?? receipt.clips.find(item => item.name.toLocaleLowerCase().includes('idle'))?.name
          ?? receipt.clips[0]?.name ?? '';
        const kind = existingPrefab?.kind ?? source.placementKind ?? (source.kind === 'entity' ? 'npc' : 'object');
        const placementKind: 'object' | 'npc' = kind === 'npc' ? 'npc' : 'object';
        const prefab = { id: prefabId, name: existingPrefab?.name ?? source.name ?? source.assetId, kind,
          components: { ...(existingPrefab?.components ?? {}), graphics: { assetId: asset.id, defaultClip: clip, autoplay: Boolean(clip) } } };
        const placedWidth = placementKind === 'npc' ? 2 : 8;
        const placedHeight = placedWidth * receipt.firstFrameHeight / receipt.firstFrameWidth;
        if (selectForPlacement && existingPrefab?.components.graphics?.assetId === asset.id && existingPrefab.components.graphics.defaultClip === clip) {
          selectPlacementBrush({ assetId: asset.id, prefabId, kind: placementKind, name: prefab.name, width: placedWidth, height: placedHeight });
          return;
        }
        const operations: EditOperation[] = [{ type: 'prefab.upsert', name: null, width: null, depth: null, assetId: null, prefab }];
        const placedId = `object-${crypto.randomUUID()}`;
        const baseX = hasMapPick ? Math.min(next.project.spaces[0].width, Math.max(0, objectX)) : next.project.spaces[0].width / 2;
        const baseZ = hasMapPick ? Math.min(next.project.spaces[0].depth, Math.max(0, objectZ)) : next.project.spaces[0].depth / 2;
        const step = Math.max(3, placedWidth * 1.5); let x = baseX; let z = baseZ;
        for (let index = 0; index < 100; index += 1) {
          const candidateX = Math.min(next.project.spaces[0].width, baseX + index % 10 * step);
          const candidateZ = Math.min(next.project.spaces[0].depth, baseZ + Math.floor(index / 10) * step);
          const occupied = next.project.placements?.some(item => Math.hypot(item.x - candidateX, item.z - candidateZ) < step * .6);
          if (!occupied) { x = candidateX; z = candidateZ; break; }
        }
        if (!selectForPlacement && !prepareOnly) operations.push({ type: 'object.place', name: null, width: null, depth: null, assetId: null, placement: {
          id: placedId, assetId: asset.id, prefabId, spaceId: next.project.spaces[0].id, x, z, width: placedWidth, height: placedHeight,
          rotation: 0, kind: placementKind, name: prefab.name, layer: 0, visible: true, locked: false,
        } });
        const response = await foundation.edit({ protocolVersion: 1, commandId: `cmd-${crypto.randomUUID()}`, projectId: next.project.id,
          expectedRevision: next.project.revision, type: 'editor.batch', operations });
        if (!response.result.accepted) throw new Error(response.result.diagnostics.map(item => item.message).join('\n'));
        show(response.snapshot);
        notifyNativePreload(asset.id);
        if (prepareOnly) return;
        setObjectAsset(asset);
        setObjectWidth(placedWidth); setObjectHeight(placedHeight);
        if (selectForPlacement) {
          if (intent === placementIntent.current) selectPlacementBrush({ assetId: asset.id, prefabId, kind: placementKind, name: prefab.name, width: placedWidth, height: placedHeight });
        }
        else { setSelectedObject(placedId); setMapTool('select'); notifyNativeFocus(placedId); setNotice(`${label} перенесён: новый анимированный instance поставлен на карту.`); }
      }} />
      <p>Asset Composer остаётся источником ассетов, а размещение выполняется мышью в редакторе мира. Общий prefab обновляет графику существующих экземпляров без потери их координат.</p>
      <label>Резервный импорт отдельного PNG/JPEG <input type="file" accept="image/png,image/jpeg" onChange={e => {
        const file = e.target.files?.[0]; e.target.value = '';
        if (file) void run(async () => { setObjectAsset(await foundation.reference(p.id, file)); setSelectedObject(''); setNotice('Изображение загружено. Выберите точку на карте и добавьте объект.'); });
      }} /></label>
      </div>
      <div style={{ display: mode === 'object' ? 'grid' : 'none', gap: 10 }}>
      {!selectedPlacement && <p>Кликните объект на карте или выберите его в списке ниже.</p>}
      <details><summary>Слои и группы · объектов: {p.placements?.length ?? 0}</summary>
        {layers.map(layer => <div key={layer} style={{ margin: '6px 0', paddingLeft: 8 }}><strong>Слой {layer}</strong>
          {(p.placements ?? []).filter(item => (item.layer ?? 0) === layer).map((item, index) => <button key={item.id} onClick={() => focusPlacement(item.id)}
            style={{ margin: 3, opacity: item.visible === false ? .5 : 1 }} title={item.groupId ? `Группа: ${item.groupId}` : 'Без группы'}>
            {item.kind === 'npc' ? 'NPC' : item.kind === 'spawn' ? 'Spawn' : 'Object'} · {item.name || `без имени ${index + 1}`}{item.locked ? ' 🔒' : ''}
          </button>)}
        </div>)}
        {groups.length > 0 && <p>Группы: {groups.map(group => <button key={group} onClick={() => focusPlacement(p.placements!.find(item => item.groupId === group)!.id)} style={{ margin: 3 }}>{group}</button>)}</p>}
      </details>
      <label>Placement <select value={selectedObject} onChange={e => focusPlacement(e.target.value)}><option value="">Новый placement</option>{p.placements?.map((o, i) => <option key={o.id} value={o.id}>{o.kind ?? 'object'} · {o.name || `без имени ${i + 1}`}</option>)}</select></label>
      <label>Тип <select value={objectKind} onChange={e => setObjectKind(e.target.value as typeof objectKind)}><option value="object">Объект</option><option value="npc">NPC placement</option><option value="spawn">Spawn point</option></select></label>
      <label>Имя <input maxLength={200} value={objectName} onChange={e => setObjectName(e.target.value)} /></label>
      <label>X, м <input type="number" step="0.01" value={objectX} onChange={e => setObjectX(Number(e.target.value))} /></label>
      <label>Z, м <input type="number" step="0.01" value={objectZ} onChange={e => setObjectZ(Number(e.target.value))} /></label>
      <label>Ширина объекта, м <input type="number" min="0.01" step="0.1" value={objectWidth} onChange={e => setObjectWidth(Number(e.target.value))} /></label>
      <label>Высота изображения, м <input type="number" min="0.01" step="0.1" value={objectHeight} onChange={e => setObjectHeight(Number(e.target.value))} /></label>
      <label>Поворот, ° <input type="number" min="-360" max="360" value={objectRotation} onChange={e => setObjectRotation(Number(e.target.value))} /></label>
      <label>Слой <input type="number" min="-10000" max="10000" value={objectLayer} onChange={e => setObjectLayer(Number(e.target.value))} /></label>
      <label>Группа <input maxLength={100} list="world-placement-groups" value={objectGroup} onChange={e => setObjectGroup(e.target.value)} /></label>
      <datalist id="world-placement-groups">{groups.map(group => <option key={group} value={group} />)}</datalist>
      <label><input type="checkbox" checked={objectVisible} onChange={e => setObjectVisible(e.target.checked)} /> Видимый</label>
      <label><input type="checkbox" checked={objectLocked} onChange={e => setObjectLocked(e.target.checked)} /> Заблокировать перемещение мышью</label>
      <button disabled={!objectAsset && !selectedObject} onClick={() => void run(async () => {
        const previous = p.placements?.find(o => o.id === selectedObject);
        const assetId = previous?.assetId ?? objectAsset?.id;
        if (!assetId) return;
        await edit('editor.batch', [{ type: previous ? 'object.transform' : 'object.place', name: null, width: null, depth: null, assetId: null,
          placement: placementDraft(previous, assetId) }]);
      })}>{selectedObject ? 'Применить положение объекта' : 'Добавить объект на карту'}</button>
      {selectedObject && <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
        <button onClick={() => void run(async () => { const item = p.placements?.find(o => o.id === selectedObject); if (item) await updatePlacements([item], { layer: (item.layer ?? 0) + 1 }); })}>Слой выше</button>
        <button onClick={() => void run(async () => { const item = p.placements?.find(o => o.id === selectedObject); if (item) await updatePlacements([item], { layer: (item.layer ?? 0) - 1 }); })}>Слой ниже</button>
      </div>}
      {groupMembers.length > 0 && <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
        <span>Группа «{objectGroup}»:</span>
        <button onClick={() => void run(() => updatePlacements(groupMembers, { visible: false }))}>Скрыть</button>
        <button onClick={() => void run(() => updatePlacements(groupMembers, { visible: true }))}>Показать</button>
        <button onClick={() => void run(() => updatePlacements(groupMembers, { locked: true }))}>Заблокировать</button>
        <button onClick={() => void run(() => updatePlacements(groupMembers, { locked: false }))}>Разблокировать</button>
      </div>}
      {selectedObject && <button onClick={() => void run(async () => { await edit('editor.batch', [{ type: 'object.remove', name: null, width: null, depth: null, assetId: null, placementId: selectedObject }]); setSelectedObject(''); })}>Удалить объект</button>}
      {selectedObject && <button onClick={() => void run(async () => {
        const source = p.placements?.find(o => o.id === selectedObject); if (!source) return;
        const copy = { ...source, id: `object-${crypto.randomUUID()}`, x: source.x + 1, z: source.z + 1, locked: false };
        if (source.name) copy.name = `${source.name} — копия`; else delete copy.name;
        await edit('editor.batch', [{ type: 'object.place', name: null, width: null, depth: null, assetId: null, placement: copy }]);
      })}>Дублировать объект</button>}
      {selectedPlacement && <PlacementInspector project={p} placement={selectedPlacement} onEdit={operations => run(() => edit('editor.batch', operations))} />}
      </div>
    </fieldset>}
    <fieldset disabled={busy} style={{ marginTop: 20, display: 'grid', gap: 12, ...vis('project') }}>
      <legend>Сохранения прохождения</legend>
      {published && <><p>Пакет r{published.project.revision}: {published.hash}</p><button onClick={() => void run(async () => { const play = await foundation.play(published.id); setSession(play.session); })}>Play: создать отдельную сессию</button></>}
      {session && <>
        <p>Сессия {session.id} · тик {session.worldTick} · {session.paused ? 'пауза' : 'работает'}</p>
        <button onClick={() => void run(async () => setSession(await foundation.snapshot(session.id)))}>Обновить состояние</button>
        <button onClick={() => void run(async () => { await foundation.stop(session.id); setSession(null); setNotice('Play остановлен. Авторский проект сохранён отдельно.'); })}>Остановить Play</button>
        <button onClick={() => void run(async () => setSession(await foundation.pause(session.id, !session.paused)))}>{session.paused ? 'Продолжить' : 'Пауза'}</button>
        <button onClick={() => void run(async () => { const saved = await foundation.saveGame(session.id); setSession(saved); setSaveId(saved.id); setPackageId(saved.packageId); setSaves(await foundation.listSaves()); setNotice('Сохранение прохождения записано.'); })}>Сохранить прохождение</button>
      </>}
      <label>Сохранённое прохождение <select value={saveId} onChange={e => {
        const saved = saves.find(s => s.id === e.target.value); setSaveId(saved?.id ?? ''); setPackageId(saved?.packageId ?? '');
      }}><option value="">Выберите сохранение</option>{saves.map(s => <option key={s.id} value={s.id}>Сохранение {s.id.slice(-8)} · тик {s.worldTick}</option>)}</select></label>
      <button disabled={!saveId || !packageId} onClick={() => void run(async () => { const play = await foundation.loadGame(saveId, packageId); setSession(play.session); setNotice('Прохождение загружено.'); })}>Загрузить прохождение</button>
    </fieldset>
  </section>;
}
