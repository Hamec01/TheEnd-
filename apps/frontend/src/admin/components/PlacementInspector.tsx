import { useEffect, useMemo, useState } from 'react';
import type { EditOperation, PrefabComponents, PrefabDefinition, ProjectDocument, WorldPlacement } from '../../engine/generated/foundation';
import { openComposerSource } from './ComposerProjectPanel';

const operation = (type: EditOperation['type']): EditOperation => ({ type, name: null, width: null, depth: null, assetId: null });

export function PlacementInspector({ project, placement, onEdit }: {
  project: ProjectDocument;
  placement: WorldPlacement;
  onEdit: (operations: EditOperation[]) => Promise<void>;
}) {
  const prefab = project.prefabs?.find(item => item.id === placement.prefabId);
  const inherited = prefab?.components;
  const effective = useMemo<PrefabComponents>(() => ({
    graphics: placement.overrides?.graphics ?? inherited?.graphics ?? { assetId: placement.assetId, defaultClip: '', autoplay: false },
    physics: placement.overrides?.physics ?? inherited?.physics,
    interaction: placement.overrides?.interaction ?? inherited?.interaction,
    audio: placement.overrides?.audio ?? inherited?.audio,
    vfx: placement.overrides?.vfx ?? inherited?.vfx,
    behavior: placement.overrides?.behavior ?? inherited?.behavior,
    links: placement.overrides?.links ?? inherited?.links,
  }), [inherited, placement]);
  const [scope, setScope] = useState<'prefab' | 'instance'>(prefab ? 'prefab' : 'instance');
  const [prefabName, setPrefabName] = useState(prefab?.name ?? placement.name ?? 'Новый prefab');
  const [assetId, setAssetId] = useState(effective.graphics!.assetId);
  const [clip, setClip] = useState(effective.graphics!.defaultClip);
  const [autoplay, setAutoplay] = useState(effective.graphics!.autoplay);
  const [physicsEnabled, setPhysicsEnabled] = useState(Boolean(effective.physics));
  const [physicsShape, setPhysicsShape] = useState<'box' | 'circle'>(effective.physics?.shape ?? 'box');
  const [solid, setSolid] = useState(effective.physics?.solid ?? true);
  const [physicsWidth, setPhysicsWidth] = useState(effective.physics?.width ?? placement.width);
  const [physicsDepth, setPhysicsDepth] = useState(effective.physics?.depth ?? placement.height);
  const [physicsRadius, setPhysicsRadius] = useState(effective.physics?.radius ?? Math.max(placement.width, placement.height) / 2);
  const [interactionEnabled, setInteractionEnabled] = useState(Boolean(effective.interaction));
  const [interactionAction, setInteractionAction] = useState<'inspect' | 'talk' | 'use' | 'enter' | 'collect' | 'spawn'>(effective.interaction?.action ?? (placement.kind === 'npc' ? 'talk' : 'inspect'));
  const [prompt, setPrompt] = useState(effective.interaction?.prompt ?? 'Взаимодействовать');
  const [interactionRadius, setInteractionRadius] = useState(effective.interaction?.radius ?? 2);
  const [interactionTarget, setInteractionTarget] = useState(effective.interaction?.targetId ?? '');
  const [behaviorEnabled, setBehaviorEnabled] = useState(Boolean(effective.behavior));
  const [behaviorType, setBehaviorType] = useState<'static' | 'wander' | 'patrol' | 'vendor' | 'hostile' | 'scripted'>(effective.behavior?.type ?? 'static');
  const [speed, setSpeed] = useState(effective.behavior?.speed ?? 0);
  const [behaviorRange, setBehaviorRange] = useState(effective.behavior?.range ?? 0);
  const [audioEnabled, setAudioEnabled] = useState(Boolean(effective.audio));
  const [soundId, setSoundId] = useState(effective.audio?.soundId ?? '');
  const [volume, setVolume] = useState(effective.audio?.volume ?? 1);
  const [audioLoop, setAudioLoop] = useState(effective.audio?.loop ?? false);
  const [vfxEnabled, setVfxEnabled] = useState(Boolean(effective.vfx));
  const [effectId, setEffectId] = useState(effective.vfx?.effectId ?? '');
  const [definitionId, setDefinitionId] = useState(effective.links?.definitionId ?? '');
  const [targetPlacementId, setTargetPlacementId] = useState(effective.links?.targetPlacementId ?? '');
  const [destinationId, setDestinationId] = useState(effective.links?.destinationId ?? '');
  const composerImport = project.composerImports?.find(item => item.atlasAssetId === assetId);

  useEffect(() => {
    const template = project.prefabs?.find(item => item.id === placement.prefabId);
    const base = scope === 'prefab' ? template?.components : {
      graphics: placement.overrides?.graphics ?? template?.components.graphics,
      physics: placement.overrides?.physics ?? template?.components.physics,
      interaction: placement.overrides?.interaction ?? template?.components.interaction,
      audio: placement.overrides?.audio ?? template?.components.audio,
      vfx: placement.overrides?.vfx ?? template?.components.vfx,
      behavior: placement.overrides?.behavior ?? template?.components.behavior,
      links: placement.overrides?.links ?? template?.components.links,
    };
    const components = base ?? { graphics: { assetId: placement.assetId, defaultClip: '', autoplay: false } };
    setPrefabName(template?.name ?? placement.name ?? 'Новый prefab');
    setAssetId(components.graphics?.assetId ?? placement.assetId); setClip(components.graphics?.defaultClip ?? ''); setAutoplay(components.graphics?.autoplay ?? false);
    setPhysicsEnabled(Boolean(components.physics)); setPhysicsShape(components.physics?.shape ?? 'box'); setSolid(components.physics?.solid ?? true);
    setPhysicsWidth(components.physics?.width ?? placement.width); setPhysicsDepth(components.physics?.depth ?? placement.height); setPhysicsRadius(components.physics?.radius ?? Math.max(placement.width, placement.height) / 2);
    setInteractionEnabled(Boolean(components.interaction)); setInteractionAction(components.interaction?.action ?? (placement.kind === 'npc' ? 'talk' : 'inspect'));
    setPrompt(components.interaction?.prompt ?? 'Взаимодействовать'); setInteractionRadius(components.interaction?.radius ?? 2); setInteractionTarget(components.interaction?.targetId ?? '');
    setBehaviorEnabled(Boolean(components.behavior)); setBehaviorType(components.behavior?.type ?? 'static'); setSpeed(components.behavior?.speed ?? 0); setBehaviorRange(components.behavior?.range ?? 0);
    setAudioEnabled(Boolean(components.audio)); setSoundId(components.audio?.soundId ?? ''); setVolume(components.audio?.volume ?? 1); setAudioLoop(components.audio?.loop ?? false);
    setVfxEnabled(Boolean(components.vfx)); setEffectId(components.vfx?.effectId ?? '');
    setDefinitionId(components.links?.definitionId ?? ''); setTargetPlacementId(components.links?.targetPlacementId ?? ''); setDestinationId(components.links?.destinationId ?? '');
  }, [placement.id, placement.prefabId, project.revision, scope]);

  function components(): PrefabComponents {
    const links = definitionId || targetPlacementId || destinationId ? {
      ...(definitionId ? { definitionId } : {}), ...(targetPlacementId ? { targetPlacementId } : {}), ...(destinationId ? { destinationId } : {}),
    } : undefined;
    return {
      graphics: { assetId, defaultClip: clip, autoplay },
      ...(physicsEnabled ? { physics: { shape: physicsShape, solid, width: Math.max(.01, physicsWidth), depth: Math.max(.01, physicsDepth), radius: Math.max(.01, physicsRadius) } } : {}),
      ...(interactionEnabled ? { interaction: { enabled: true, action: interactionAction, prompt, radius: Math.max(.01, interactionRadius), ...(interactionTarget ? { targetId: interactionTarget } : {}) } } : {}),
      ...(behaviorEnabled ? { behavior: { type: behaviorType, speed: Math.max(0, speed), range: Math.max(0, behaviorRange) } } : {}),
      ...(audioEnabled && soundId ? { audio: { soundId, volume: Math.min(1, Math.max(0, volume)), loop: audioLoop } } : {}),
      ...(vfxEnabled && effectId ? { vfx: { effectId } } : {}),
      ...(links ? { links } : {}),
    };
  }
  function changedPlacement(prefabId: string | null, overrides: PrefabComponents | null, fallbackAsset = assetId): WorldPlacement {
    const next = { ...placement, assetId: fallbackAsset };
    delete next.prefabId; delete next.overrides;
    if (prefabId) next.prefabId = prefabId;
    if (overrides) next.overrides = overrides;
    return next;
  }
  async function createPrefab(variant: boolean) {
    const id = `prefab-${crypto.randomUUID()}`;
    const definition: PrefabDefinition = { id, name: variant ? `${prefabName} — вариант` : prefabName, kind: placement.kind ?? 'object', components: components() };
    await onEdit([{ ...operation('prefab.upsert'), prefab: definition }, { ...operation('object.transform'), placement: changedPlacement(id, null, definition.components.graphics?.assetId ?? placement.assetId) }]);
    setScope('prefab');
  }
  async function assignPrefab(id: string) {
    if (!id) { await onEdit([{ ...operation('object.transform'), placement: changedPlacement(null, null, effective.graphics?.assetId ?? placement.assetId) }]); return; }
    const selected = project.prefabs?.find(item => item.id === id); if (!selected) return;
    await onEdit([{ ...operation('object.transform'), placement: changedPlacement(id, null, selected.components.graphics?.assetId ?? placement.assetId) }]);
    setScope('prefab');
  }
  async function save() {
    if (scope === 'prefab' && prefab) await onEdit([{ ...operation('prefab.upsert'), prefab: { ...prefab, name: prefabName, components: components() } }]);
    else await onEdit([{ ...operation('object.transform'), placement: changedPlacement(placement.prefabId ?? null, components()) }]);
  }

  return <section style={{ border: '1px solid #52616b', borderRadius: 8, padding: 10, display: 'grid', gap: 9 }}>
    <h3 style={{ margin: 0 }}>Компоненты: {placement.name || placement.id}</h3>
    <label>Prefab <select value={placement.prefabId ?? ''} onChange={event => void assignPrefab(event.target.value)}>
      <option value="">Без prefab</option>{project.prefabs?.map(item => <option key={item.id} value={item.id}>{item.name} · {item.kind}</option>)}
    </select></label>
    {!prefab && <button onClick={() => void createPrefab(false)}>Создать prefab из placement</button>}
    {prefab && <button onClick={() => void createPrefab(true)}>Создать независимый вариант prefab</button>}
    <label>Редактировать <select value={scope} onChange={event => setScope(event.target.value as typeof scope)}><option value="prefab" disabled={!prefab}>Общий prefab</option><option value="instance">Overrides этого instance</option></select></label>
    {scope === 'prefab' && <label>Название prefab <input maxLength={200} value={prefabName} onChange={event => setPrefabName(event.target.value)} /></label>}

    <details open><summary>Графика и клип</summary>
      <label>Asset <select value={assetId} onChange={event => { setAssetId(event.target.value); setClip(''); }}>
        {project.assets.filter(item => item.mediaType.startsWith('image/')).map(item => <option key={item.id} value={item.id}>{item.id}</option>)}
      </select></label>
      <label>Клип <select value={clip} onChange={event => setClip(event.target.value)}><option value="">Статичный первый кадр</option>{composerImport?.clips.map(item => <option key={item.name} value={item.name}>{item.name} · {item.frameCount} кадров</option>)}</select></label>
      <label><input type="checkbox" checked={autoplay} onChange={event => setAutoplay(event.target.checked)} /> Автовоспроизведение клипа</label>
      {composerImport && <button onClick={() => openComposerSource({ projectId: composerImport.sourceProjectId, kind: composerImport.sourceKind, assetId: composerImport.sourceAssetId, revision: composerImport.sourceRevision })}>Редактировать исходник в Composer</button>}
    </details>

    <details><summary><label><input type="checkbox" checked={physicsEnabled} onChange={event => setPhysicsEnabled(event.target.checked)} /> Physics / collider</label></summary>
      <label>Форма <select value={physicsShape} onChange={event => setPhysicsShape(event.target.value as typeof physicsShape)}><option value="box">Box</option><option value="circle">Circle</option></select></label>
      <label><input type="checkbox" checked={solid} onChange={event => setSolid(event.target.checked)} /> Solid</label>
      {physicsShape === 'box' ? <><label>Ширина <input type="number" min=".01" step=".1" value={physicsWidth} onChange={event => setPhysicsWidth(Number(event.target.value))} /></label><label>Глубина <input type="number" min=".01" step=".1" value={physicsDepth} onChange={event => setPhysicsDepth(Number(event.target.value))} /></label></> : <label>Радиус <input type="number" min=".01" step=".1" value={physicsRadius} onChange={event => setPhysicsRadius(Number(event.target.value))} /></label>}
    </details>

    <details><summary><label><input type="checkbox" checked={interactionEnabled} onChange={event => setInteractionEnabled(event.target.checked)} /> Interaction area</label></summary>
      <label>Действие <select value={interactionAction} onChange={event => setInteractionAction(event.target.value as typeof interactionAction)}><option value="inspect">Осмотреть</option><option value="talk">Разговор</option><option value="use">Использовать</option><option value="enter">Войти</option><option value="collect">Собрать</option><option value="spawn">Запустить spawn</option></select></label>
      <label>Подсказка <input maxLength={200} value={prompt} onChange={event => setPrompt(event.target.value)} /></label>
      <label>Радиус <input type="number" min=".01" step=".1" value={interactionRadius} onChange={event => setInteractionRadius(Number(event.target.value))} /></label>
      <label>Target ID <input maxLength={100} value={interactionTarget} onChange={event => setInteractionTarget(event.target.value)} /></label>
    </details>

    {(placement.kind === 'npc' || placement.kind === 'spawn') && <details><summary><label><input type="checkbox" checked={behaviorEnabled} onChange={event => setBehaviorEnabled(event.target.checked)} /> Behavior</label></summary>
      <label>Режим <select value={behaviorType} onChange={event => setBehaviorType(event.target.value as typeof behaviorType)}><option value="static">Static</option><option value="wander">Wander</option><option value="patrol">Patrol</option><option value="vendor">Vendor</option><option value="hostile">Hostile</option><option value="scripted">Scripted</option></select></label>
      <label>Скорость <input type="number" min="0" step=".1" value={speed} onChange={event => setSpeed(Number(event.target.value))} /></label>
      <label>Радиус/дальность <input type="number" min="0" step=".1" value={behaviorRange} onChange={event => setBehaviorRange(Number(event.target.value))} /></label>
    </details>}

    <details><summary>Звук, VFX и связи</summary>
      <label><input type="checkbox" checked={audioEnabled} onChange={event => setAudioEnabled(event.target.checked)} /> Sound binding</label>
      {audioEnabled && <><label>Sound ID <input maxLength={100} value={soundId} onChange={event => setSoundId(event.target.value)} /></label><label>Громкость <input type="number" min="0" max="1" step=".05" value={volume} onChange={event => setVolume(Number(event.target.value))} /></label><label><input type="checkbox" checked={audioLoop} onChange={event => setAudioLoop(event.target.checked)} /> Loop</label></>}
      <label><input type="checkbox" checked={vfxEnabled} onChange={event => setVfxEnabled(event.target.checked)} /> VFX binding</label>
      {vfxEnabled && <label>Effect ID <input maxLength={100} value={effectId} onChange={event => setEffectId(event.target.value)} /></label>}
      <label>Definition ID <input maxLength={100} value={definitionId} onChange={event => setDefinitionId(event.target.value)} /></label>
      <label>Связанный placement <select value={targetPlacementId} onChange={event => setTargetPlacementId(event.target.value)}><option value="">Нет</option>{project.placements?.filter(item => item.id !== placement.id).map(item => <option key={item.id} value={item.id}>{item.name || item.id}</option>)}</select></label>
      <label>Destination ID <input maxLength={100} value={destinationId} onChange={event => setDestinationId(event.target.value)} /></label>
    </details>

    <button disabled={!assetId || scope === 'prefab' && !prefab || scope === 'prefab' && !prefabName.trim()} onClick={() => void save()}>{scope === 'prefab' ? 'Сохранить общий prefab' : 'Сохранить overrides instance'}</button>
    {placement.overrides && <button onClick={() => void onEdit([{ ...operation('object.transform'), placement: changedPlacement(placement.prefabId ?? null, null, effective.graphics?.assetId ?? placement.assetId) }])}>Очистить instance overrides</button>}
  </section>;
}
