import { useState } from 'react';
import { VillageThumbnail } from './VillageObjectArt';
import { labels, type VillageProject } from './villageApi';

interface Props { project: VillageProject; selected: string | null; tool: string; onSelect: (id: string) => void; onTool: (tool: string) => void; hidden: Set<string>; locked: Set<string>; onHide: (id: string) => void; onLock: (id: string) => void }
export function VillageScenePanel({ project, selected, tool, onSelect, onTool, hidden, locked, onHide, onLock }: Props) {
  const [query, setQuery] = useState('');
  return <aside className="village-scene-panel">
    <h3>Сцена <small>{project.objects.length} объектов</small></h3>
    <input aria-label="Поиск объектов сцены" placeholder="Найти объект…" value={query} onChange={e => setQuery(e.target.value)} />
    <div className="village-outliner" role="list" aria-label="Объекты сцены">{project.objects.filter(o => `${o.name} ${labels[o.kind]}`.toLowerCase().includes(query.toLowerCase())).map(o => <div key={o.id} role="listitem" className={selected === o.id ? 'is-selected' : ''}>
      <button className="village-object-name" onClick={() => onSelect(o.id)} title={`${labels[o.kind]} · ${o.id}`}><span>{labels[o.kind]}</span>{o.name}</button>
      <button aria-label={`${hidden.has(o.id) ? 'Показать' : 'Скрыть'} ${o.name}`} title="Видимость только в редакторе" onClick={() => onHide(o.id)}>{hidden.has(o.id) ? '○' : '◉'}</button>
      <button aria-label={`${locked.has(o.id) ? 'Разблокировать' : 'Заблокировать'} ${o.name}`} title="Защитить от случайного перетаскивания" onClick={() => onLock(o.id)}>{locked.has(o.id) ? '🔒' : '◇'}</button>
    </div>)}</div>
    <h3>Библиотека</h3><p>Перетащите на сцену или выберите и поставьте кликом.</p>
    <div className="village-asset-library">{Object.entries(labels).map(([kind, name]) => <button key={kind} draggable className={tool === `place:${kind}` ? 'is-selected' : ''} aria-label={`Разместить: ${name}`} onDragStart={e => { e.dataTransfer.setData('application/x-theend-kind', kind); e.dataTransfer.effectAllowed = 'copy'; }} onClick={() => onTool(`place:${kind}`)}><VillageThumbnail kind={kind} /><span>{name}</span></button>)}</div>
  </aside>;
}
