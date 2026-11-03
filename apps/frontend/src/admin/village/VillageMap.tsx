import { useEffect, useMemo, useRef, useState, type PointerEvent } from 'react';
import { distance, labels, type Placement, type Point, type TerrainStroke, type VillageProject, type VillageState } from './villageApi';
import { clamp, collisionRadius, objectBounds, scenePoint, transformed, type TransformMode } from './sceneGeometry';
import { VillageObjectArt } from './VillageObjectArt';
import { skillPointerInput, type SkillInputMode } from './skillInput';
import { gameZoom, gameViewSpan } from './gameCamera';

interface Props {
  project: VillageProject; state?: VillageState; selected: string | null; tool: string; debug: boolean;
  snap: boolean; snapStep: number; grid: boolean; names: boolean; brushRadius: number; hiddenIds: Set<string>; lockedIds: Set<string>;
  onPick: (point: Point, id?: string) => void; onPlace: (kind: string, point: Point) => void;
  onTransform: (object: Placement) => void; onStroke: (stroke: TerrainStroke) => void; onTool: (tool: string) => void;
  onUndo: () => void; onRedo: () => void; onDelete: () => void; onDuplicate: () => void;
  onAim: (point: Point) => void; onOrder: (point: Point, id?: string) => void; onKeys: (code: string, down: boolean) => void; onBlur: () => void;
  castPreview?: { range: number; inputMode: SkillInputMode }; onCast: (point: Point) => void; onCancelCast: () => void;
}
interface Camera { x: number; z: number; zoom: number }
type Drag = { original: Placement; start: Point; current: Placement; mode: TransformMode };
const color = (material: string) => material === 'grass' ? 'url(#village-grass)' : material === 'water' ? '#367788' : material === 'sand' ? '#c4b07b' : '#968363';
function Stroke({ stroke }: { stroke: TerrainStroke }) {
  if (!stroke.points.length) return null;
  const points = stroke.points;
  return points.length === 1 ? <circle cx={points[0].x} cy={points[0].z} r={stroke.radius} fill={color(stroke.material)} /> : <path d={points.map((p, i) => `${i ? 'L' : 'M'}${p.x} ${p.z}`).join(' ')} fill="none" stroke={color(stroke.material)} strokeWidth={stroke.radius * 2} strokeLinecap="round" strokeLinejoin="round" />;
}
export function VillageMap(props: Props) {
  const { project, state, selected, tool, onPick, onAim, onKeys, onBlur, debug } = props;
  const svg = useRef<SVGSVGElement>(null);
  const drag = useRef<Drag | null>(null);
  const painting = useRef<TerrainStroke | null>(null);
  const pan = useRef<{ camera: Camera; start: Point; inverse: DOMMatrix } | null>(null);
  const space = useRef(false);
  const castHeld = useRef(false);
  const [camera, setCamera] = useState<Camera>({ x: project.width / 2, z: project.depth / 2, zoom: 1 });
  const [draft, setDraft] = useState<Placement | null>(null);
  const [strokeDraft, setStrokeDraft] = useState<TerrainStroke | null>(null);
  const [cursor, setCursor] = useState<Point | null>(null);
  const [hovering, setHovering] = useState(false);
  const playing = !!state;
  const [followPlayer, setFollowPlayer] = useState(true);
  const [aspect, setAspect] = useState(16 / 9);
  useEffect(() => { setCamera({ x: project.width / 2, z: project.depth / 2, zoom: 1 }); setFollowPlayer(true); }, [project.width, project.depth, playing]);
  useEffect(() => {
    const node = svg.current; if (!node) return;
    const observer = new ResizeObserver(([entry]) => { if (entry.contentRect.height > 0) setAspect(entry.contentRect.width / entry.contentRect.height); });
    observer.observe(node); return () => observer.disconnect();
  }, []);
  function world(clientX: number, clientY: number): Point {
    const matrix = svg.current?.getScreenCTM();
    if (!matrix) return project.spawn;
    const p = new DOMPoint(clientX, clientY).matrixTransform(matrix.inverse()); return { x: p.x, z: p.y };
  }
  useEffect(() => {
    const node = svg.current; if (!node) return;
    function wheel(event: WheelEvent) {
      event.preventDefault(); const p = world(event.clientX, event.clientY);
      setCamera(old => { const requested = old.zoom * Math.exp(-event.deltaY * .0015); if (playing) return { ...old, zoom: gameZoom(requested) }; const zoom = clamp(requested, .5, 8); return { zoom, x: old.x + (p.x - old.x) * (1 - old.zoom / zoom), z: old.z + (p.z - old.z) * (1 - old.zoom / zoom) }; });
    }
    node.addEventListener('wheel', wheel, { passive: false }); return () => node.removeEventListener('wheel', wheel);
  }, [playing]);
  function fit() { setCamera({ x: project.width / 2, z: project.depth / 2, zoom: 1 }); setFollowPlayer(true); }
  function focus() {
    if (state) { setFollowPlayer(true); return; }
    const o = project.objects.find(o => o.id === selected); if (!o) return;
    const b = objectBounds(o.kind), scale = o.scale ?? 1;
    setCamera({ x: o.position.x, z: o.position.z - (o.kind === 'arena' ? 0 : b.height * scale * .35), zoom: clamp(Math.min(project.width / (b.width * scale * 2), project.depth / (b.height * scale * 2)), .5, 6) });
  }
  function cancel() { drag.current = null; painting.current = null; pan.current = null; space.current = false; castHeld.current = false; setDraft(null); setStrokeDraft(null); }
  function down(event: PointerEvent<SVGSVGElement>) {
    const p = world(event.clientX, event.clientY);
    if (state && event.button === 2) {
      castHeld.current = false; props.onCancelCast();
      event.preventDefault(); event.currentTarget.focus(); onAim(p);
      props.onOrder(p, (event.target as Element).closest('[data-object]')?.getAttribute('data-object') ?? undefined); return;
    }
    if (event.button === 1 || (!state && event.button === 2) || (event.button === 0 && !state && (space.current || tool === 'pan'))) {
      const inverse = svg.current?.getScreenCTM()?.inverse(); if (inverse) { pan.current = { camera: { ...camera, ...center }, start: p, inverse }; setFollowPlayer(false); event.currentTarget.setPointerCapture(event.pointerId); } event.preventDefault(); return;
    }
    if (event.button !== 0) return;
    event.currentTarget.focus(); event.currentTarget.setPointerCapture(event.pointerId); onAim(p);
    if (state) {
      if (props.castPreview) {
        const result = skillPointerInput(props.castPreview.inputMode, 'down', castHeld.current); castHeld.current = result.held;
        if (result.fire) props.onCast(p); return;
      }
      onPick(p, (event.target as Element).closest('[data-object]')?.getAttribute('data-object') ?? undefined);
      return;
    }
    if (tool.startsWith('terrain:')) { const stroke = { material: tool.slice(8), radius: props.brushRadius, points: [scenePoint(p, project.width, project.depth, false, 1)] }; painting.current = stroke; setStrokeDraft(stroke); return; }
    if (tool === 'spawn' || tool.startsWith('place:')) { onPick(scenePoint(p, project.width, project.depth, props.snap, props.snapStep)); return; }
    const target = event.target as Element;
    const id = target.closest('[data-object]')?.getAttribute('data-object') ?? undefined;
    const o = project.objects.find(o => o.id === id);
    if (!o || props.lockedIds.has(o.id)) { onPick(p); return; }
    onPick(p, o.id);
    const handle = target.closest('[data-handle]')?.getAttribute('data-handle');
    const mode: TransformMode = handle === 'rotate' || handle === 'scale' ? handle : tool === 'rotate' || tool === 'scale' ? tool : 'move';
    drag.current = { original: structuredClone(o), current: o, start: p, mode };
  }
  function move(event: PointerEvent<SVGSVGElement>) {
    const p = world(event.clientX, event.clientY); onAim(p); setCursor(p);
    if (pan.current) { const panState = pan.current, q = new DOMPoint(event.clientX, event.clientY).matrixTransform(panState.inverse); setCamera({ ...panState.camera, x: panState.camera.x - q.x + panState.start.x, z: panState.camera.z - q.y + panState.start.z }); return; }
    if (state) return;
    if (drag.current) { const d = drag.current, next = transformed(d.original, d.start, p, d.mode, project.width, project.depth, props.snap !== event.ctrlKey, props.snapStep); d.current = next; setDraft(next); }
    else if (painting.current) {
      const stroke = painting.current, next = scenePoint(p, project.width, project.depth, false, 1);
      if (distance(next, stroke.points[stroke.points.length - 1]) > .08 && stroke.points.length < 2000) { const updated = { ...stroke, points: [...stroke.points, next] }; painting.current = updated; setStrokeDraft(updated); }
    }
  }
  function up(event: PointerEvent<SVGSVGElement>) {
    if (state && props.castPreview) {
      const result = skillPointerInput(props.castPreview.inputMode, 'up', castHeld.current); castHeld.current = result.held;
      if (result.fire) props.onCast(world(event.clientX, event.clientY));
    }
    const d = drag.current, stroke = painting.current; drag.current = null; painting.current = null; pan.current = null; setDraft(null); setStrokeDraft(null);
    if (d && JSON.stringify(d.current) !== JSON.stringify(d.original)) props.onTransform(d.current);
    if (stroke) props.onStroke(stroke);
    if (event.currentTarget.hasPointerCapture(event.pointerId)) event.currentTarget.releasePointerCapture(event.pointerId);
  }
  const objects: (Placement & { hp?: number; maxHp?: number })[] = project.objects.filter(o => (!state || o.kind !== 'enemy') && (state || !props.hiddenIds.has(o.id))).map(o => draft?.id === o.id ? draft : state?.npcs?.some(n => n.objectId === o.id) ? { ...o, position: state.npcs.find(n => n.objectId === o.id)!.position } : o);
  if (state) { for (const enemy of state.enemies.filter(e => e.hp > 0)) { const source = project.objects.find(o => o.id === enemy.id); objects.push({ ...source, id: enemy.id, kind: 'enemy', npcId: enemy.npcId ?? source?.npcId, name: project.npcDefinitions?.find(n => n.id === enemy.npcId)?.name ?? source?.name ?? 'Противник', position: enemy.position, hp: enemy.hp, maxHp: enemy.maxHp }); } objects.push({ id: 'player', kind: 'player', name: 'Вы', position: state.player }); }
  const chosen = draft ?? project.objects.find(o => o.id === selected);
  const terrain = useMemo(() => project.terrain.map((t, i) => t !== 'grass' && <rect key={i} x={i % project.width} y={Math.floor(i / project.width)} width={1.02} height={1.02} fill={color(t)} opacity={.9} />), [project.terrain, project.width]);
  const span = state ? gameViewSpan(camera.zoom, aspect) : { width: project.width / camera.zoom, depth: project.depth / camera.zoom };
  const center = state && followPlayer ? { x: state.player.x, z: state.player.z - .6 } : camera;
  function changeZoom(factor: number) { setCamera(c => ({ ...c, zoom: playing ? gameZoom(c.zoom * factor) : clamp(c.zoom * factor, .5, 8) })); }
  function overlay(o: Placement) {
    const b = objectBounds(o.kind), scale = o.scale ?? 1, top = o.kind === 'arena' ? -6 : -b.height + .25, h = .17 / camera.zoom / scale;
    return <g data-object={o.id} transform={`translate(${o.position.x} ${o.position.z}) rotate(${o.rotation ?? 0}) scale(${scale})`} className="village-gizmo">
      <rect x={-b.width / 2} y={top} width={b.width} height={b.height} fill="none" stroke="#ffdd8a" strokeWidth={.06 / camera.zoom / scale} strokeDasharray={`${.22 / camera.zoom / scale} ${.1 / camera.zoom / scale}`} pointerEvents="none" />
      {[[-b.width / 2, top], [b.width / 2, top], [-b.width / 2, top + b.height], [b.width / 2, top + b.height]].map(([x, z], i) => <rect key={i} data-handle="scale" x={x - h} y={z - h} width={h * 2} height={h * 2} fill="#ffdd8a" stroke="#473f29" strokeWidth={.04 / scale / camera.zoom} style={{ cursor: 'nwse-resize' }} />)}
      <path d={`M0 ${top} V${top - 1 / scale}`} stroke="#ffdd8a" strokeWidth={.05 / camera.zoom / scale} pointerEvents="none" /><circle data-handle="rotate" cy={top - 1 / scale} r={h * 1.3} fill="#7bafbb" stroke="#f4e8b5" strokeWidth={.05 / scale / camera.zoom} style={{ cursor: 'grab' }} /><path d="M-.3 0H.3 M0-.3V.3" fill="none" stroke="#fff1ba" strokeWidth={.08 / camera.zoom / scale} pointerEvents="none" />
    </g>;
  }
  const placementKind = tool.startsWith('place:') ? tool.slice(6) : null;
  return <div className="village-scene-view">
    <div className="village-view-toolbar"><button disabled={playing && camera.zoom <= 1} onClick={() => changeZoom(1 / 1.25)} aria-label="Отдалить сцену">−</button><button onClick={fit} title={playing ? 'Базовое игровое приближение' : 'Масштаб всей карты'}>{Math.round(camera.zoom * 100)}%</button><button disabled={playing && camera.zoom >= 2} onClick={() => changeZoom(1.25)} aria-label="Приблизить сцену">+</button>{!playing && <button onClick={fit}>Вся карта</button>}<button disabled={!playing && !selected} onClick={focus}>{playing ? 'К герою' : 'F · К объекту'}</button><span>{cursor ? `X ${cursor.x.toFixed(2)} · Z ${cursor.z.toFixed(2)}` : playing ? 'Игровая камера' : 'Свободная сцена'}</span></div>
    <svg ref={svg} className={`village-map ${!state && tool === 'pan' ? 'is-pan' : ''}`} viewBox={`${center.x - span.width / 2} ${center.z - span.depth / 2} ${span.width} ${span.depth}`} tabIndex={0} role="application" aria-label={state ? 'Игровая карта. ПКМ движение и атака, Z боевой режим, ЛКМ взаимодействие' : 'Свободная сцена: перетаскивание, поворот, масштаб объектов'} onBlur={() => { cancel(); onBlur(); }} onContextMenu={e => e.preventDefault()} onPointerDown={down} onPointerMove={move} onPointerUp={up} onPointerCancel={() => { cancel(); props.onCancelCast(); }} onLostPointerCapture={cancel} onPointerEnter={() => setHovering(true)} onPointerLeave={() => setHovering(false)}
      onDragOver={e => e.preventDefault()} onDrop={e => { e.preventDefault(); const kind = e.dataTransfer.getData('application/x-theend-kind'); if (labels[kind]) props.onPlace(kind, scenePoint(world(e.clientX, e.clientY), project.width, project.depth, props.snap, props.snapStep)); }}
      onKeyDown={e => {
        if (state) { if (e.code === 'Escape') { e.preventDefault(); castHeld.current = false; props.onCancelCast(); return; } if (e.code === 'KeyQ') { e.preventDefault(); if (!e.repeat) onKeys(e.code, true); } return; }
        if (e.code === 'Space') { e.preventDefault(); space.current = true; }
        else if (e.code === 'Escape') { cancel(); props.onTool('select'); }
        else if ((e.ctrlKey || e.metaKey) && e.code === 'KeyZ') { e.preventDefault(); if (e.shiftKey) props.onRedo(); else props.onUndo(); }
        else if ((e.ctrlKey || e.metaKey) && e.code === 'KeyD') { e.preventDefault(); props.onDuplicate(); }
        else if (e.code === 'Delete') { e.preventDefault(); props.onDelete(); }
        else if (e.code === 'KeyF') { e.preventDefault(); focus(); }
        else if (e.code === 'Home') { e.preventDefault(); fit(); }
        else if (e.code === 'KeyW' || e.code === 'KeyV') props.onTool('select');
        else if (e.code === 'KeyE') props.onTool('rotate');
        else if (e.code === 'KeyR') props.onTool('scale');
      }} onKeyUp={e => { if (e.code === 'Space') space.current = false; if (state) onKeys(e.code, false); }}>
      <defs><pattern id="village-grass" width="3" height="3" patternUnits="userSpaceOnUse"><svg width="3" height="3" viewBox="362 0 362 362"><image href="/assets/village-prototype/ground.png" width="1448" height="1086" /></svg></pattern><pattern id="village-grid" width={props.snapStep} height={props.snapStep} patternUnits="userSpaceOnUse"><path d={`M${props.snapStep} 0H0V${props.snapStep}`} fill="none" stroke="#e4e9c4" strokeWidth={.025 / camera.zoom} opacity={.3} /></pattern><clipPath id="village-world-clip"><rect width={project.width} height={project.depth} /></clipPath></defs>
      <rect x={center.x - span.width} y={center.z - span.depth} width={span.width * 2} height={span.depth * 2} fill="#18251f" />
      <g clipPath="url(#village-world-clip)"><rect width={project.width} height={project.depth} fill="#56754a" /><rect width={project.width} height={project.depth} fill="url(#village-grass)" />{terrain}{project.terrainStrokes?.map((stroke, i) => <Stroke key={i} stroke={stroke} />)}{strokeDraft && <Stroke stroke={strokeDraft} />}</g><g>
        {!state && props.grid && <rect width={project.width} height={project.depth} fill="url(#village-grid)" pointerEvents="none" />}
        {state?.enemies.filter(e => e.hp > 0 && e.windup > 0).map(e => <circle key={e.id} cx={e.attackPoint.x} cy={e.attackPoint.z} r={1.05} fill="#ee533b" fillOpacity={.35} stroke="#ffb38a" strokeWidth={.08} />)}
        {state && state.swingTime > 0 && <path transform={`translate(${state.player.x} ${state.player.z}) rotate(${Math.atan2(state.swingDirection.z, state.swingDirection.x) * 180 / Math.PI})`} d="M0 0 L1.04 -2.05 A2.3 2.3 0 0 1 1.04 2.05 Z" fill="#fff0b3" opacity={.38} />}
        {objects.sort((a, b) => (a.renderLayer ?? 0) - (b.renderLayer ?? 0) || a.position.z - b.position.z).map(o => <g key={o.id} data-object={o.id} data-scale={o.scale ?? 1} data-rotation={o.rotation ?? 0} transform={`translate(${o.position.x} ${o.position.z})`} style={{ cursor: state ? 'crosshair' : props.lockedIds.has(o.id) ? 'not-allowed' : 'grab' }}><g transform={`rotate(${o.rotation ?? 0}) scale(${o.scale ?? 1})`}><VillageObjectArt kind={o.appearance ?? o.kind} facingLeft={o.kind === 'player' ? state?.facingLeft : (state?.npcs?.find(n => n.objectId === o.id)?.facingLeft ?? (o.kind === 'enemy' && state ? o.position.x > state.player.x : false))} spriteUrl={(() => { const npc = project.npcDefinitions?.find(n => n.id === o.npcId); return npc ? (state?.npcs?.find(n => n.objectId === o.id)?.facingLeft || o.kind === 'enemy' && state && o.position.x > state.player.x) ? npc.spriteLeftUrl : npc.spriteRightUrl : undefined; })()} />{o.kind === 'arena' && state?.arenaActive && <circle r={5.8} fill="none" stroke="#f4c775" strokeWidth={.12} />}</g>
          {state?.orderKind === 'attack' && state.orderTargetId === o.id && <ellipse rx={.8} ry={.4} fill="none" stroke="#ff997d" strokeWidth={.09} pointerEvents="none" />}
          {debug && collisionRadius(o) > 0 && <circle r={collisionRadius(o)} fill="#87d3cc" fillOpacity={.12} stroke="#ace9d0" strokeWidth={.05 / camera.zoom} pointerEvents="none" />}
          {(state || props.names || selected === o.id) && <text y={o.kind === 'arena' ? -4.8 * (o.scale ?? 1) : .7} textAnchor="middle" fontSize={.43 / Math.sqrt(camera.zoom)} fill="#fff7d4" stroke="#20382a" strokeWidth={.09 / camera.zoom} paintOrder="stroke" pointerEvents="none">{o.name}</text>}
          {state?.npcs?.find(n => n.objectId === o.id)?.activity && <text y={1.15} textAnchor="middle" fontSize={.3} fill="#e2d6a7" stroke="#20382a" strokeWidth={.05} paintOrder="stroke" pointerEvents="none">{state.npcs.find(n => n.objectId === o.id)?.activity}</text>}
          {o.hp !== undefined && <><rect x={-.6} y={-1.9} width={1.2} height={.14} fill="#35242a" /><rect x={-.6} y={-1.9} width={1.2 * o.hp / (o.maxHp ?? 1)} height={.14} fill="#e99069" /></>}
        </g>)}
        {!state && <g transform={`translate(${project.spawn.x} ${project.spawn.z})`}><circle r={.4} fill="none" stroke="#f6db8c" strokeWidth={.08} /><path d="M0-.3V.3M-.3 0H.3" stroke="#ffefb1" strokeWidth={.06} />{props.names && <text y={.9} textAnchor="middle" fontSize={.4} fill="#ffefb1">Старт</text>}</g>}
        {state?.mode === 'combat' && props.castPreview && cursor && (() => {
          const dx = cursor.x - state.player.x, dz = cursor.z - state.player.z, angle = Math.atan2(dz, dx) * 180 / Math.PI;
          const range = props.castPreview.range;
          return <g transform={`translate(${state.player.x} ${state.player.z}) rotate(${angle})`} pointerEvents="none"><path d={`M0 -.25H${range}V.25H0Z`} fill="#a3e6f0" opacity={.25} /><path d={`M0 0H${range} M${range - .5} -.35L${range} 0L${range - .5} .35`} stroke="#c4f5ff" strokeWidth={.08} fill="none" /></g>;
        })()}
        {state?.destination && <g transform={`translate(${state.destination.x} ${state.destination.z})`} pointerEvents="none"><circle r={.35} fill="none" stroke="#f5db87" strokeWidth={.07} /><path d="M-.5 0H.5 M0-.5V.5" stroke="#f5db87" strokeWidth={.05} /></g>}
        {state?.projectiles.map((p, i) => <circle key={i} cx={p.position.x} cy={p.position.z} r={.25} fill="#9deaf7" stroke="#f0ffff" strokeWidth={.1} />)}
        {!state && placementKind && cursor && hovering && <g transform={`translate(${cursor.x} ${cursor.z})`} opacity={.6} pointerEvents="none"><VillageObjectArt kind={placementKind} /></g>}
        {!state && tool.startsWith('terrain:') && cursor && hovering && <circle cx={cursor.x} cy={cursor.z} r={props.brushRadius} fill="#efe0a6" fillOpacity={.12} stroke="#fff1c3" strokeWidth={.06 / camera.zoom} pointerEvents="none" />}
      </g>
      <rect width={project.width} height={project.depth} fill="none" stroke="#7f997a" strokeWidth={.06 / camera.zoom} pointerEvents="none" />
      {!state && chosen && !props.hiddenIds.has(chosen.id) && !props.lockedIds.has(chosen.id) && overlay(chosen)}
      <title>{state ? 'Деревня: игровые взаимодействия исполняются в C#' : 'Свободная сцена: W перемещение, E поворот, R масштаб, F фокус, средняя кнопка — камера'}</title>
    </svg>
  </div>;
}
