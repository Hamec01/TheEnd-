import { useEffect, useMemo, useState } from 'react';
import { foundation } from '../../engine/foundationClient';
import type { LibraryEntry, LibraryIndex } from '../../engine/generated/foundation';

const CATEGORY_LABELS: Record<LibraryEntry['category'], string> = {
  environment: 'Природа', building: 'Здания', surface: 'Поверхности', character: 'Персонажи', item: 'Предметы', vfx: 'Эффекты умений',
};

/** Ready Composer sprites read by C# straight from disk: no Composer window, no export, instant reuse. */
export function AssetLibraryPanel({ busy, onChoose }: { busy: boolean; onChoose: (entry: LibraryEntry) => Promise<void> }) {
  const [index, setIndex] = useState<LibraryIndex | null>(null);
  const [error, setError] = useState('');
  const [category, setCategory] = useState<LibraryEntry['category']>('environment');
  const [query, setQuery] = useState('');
  const [choosing, setChoosing] = useState('');
  const load = () => { setError(''); foundation.library().then(setIndex).catch(e => setError(e instanceof Error ? e.message : String(e))); };
  useEffect(load, []);
  const counts = useMemo(() => {
    const result: Partial<Record<LibraryEntry['category'], number>> = {};
    for (const entry of index?.entries ?? []) result[entry.category] = (result[entry.category] ?? 0) + 1;
    return result;
  }, [index]);
  const needle = query.trim().toLocaleLowerCase('ru');
  const visible = (index?.entries ?? []).filter(entry => entry.category === category &&
    (!needle || `${entry.name} ${entry.group} ${entry.pack}`.toLocaleLowerCase('ru').includes(needle)));

  return <details open>
    <summary>Библиотека спрайтов · {index?.entries.length ?? '…'}</summary>
    <p style={{ margin: '6px 0' }}>Готовые рисунки Asset Composer читаются прямо с диска. Выберите спрайт и ставьте его кликами по карте.</p>
    {error && <p role="alert" style={{ color: '#f87171' }}>{error} <button type="button" onClick={load}>Повторить</button></p>}
    {index?.diagnostics.map(item => <p key={item.path} role="alert" style={{ color: '#fbbf24' }}>{item.message}</p>)}
    <div style={{ display: 'flex', gap: 5, flexWrap: 'wrap' }}>
      {(Object.keys(CATEGORY_LABELS) as LibraryEntry['category'][]).filter(item => counts[item]).map(item =>
        <button type="button" key={item} aria-pressed={category === item} onClick={() => setCategory(item)}
          style={{ borderColor: category === item ? '#f59e0b' : undefined }}>{CATEGORY_LABELS[item]} · {counts[item]}</button>)}
      <button type="button" onClick={load}>Обновить</button>
    </div>
    <label style={{ display: 'grid', gap: 4, marginTop: 8 }}>Поиск <input value={query} onChange={event => setQuery(event.target.value)} placeholder="дуб, кузница, дорога…" /></label>
    <div style={{ maxHeight: 420, overflow: 'auto', display: 'grid', gridTemplateColumns: 'repeat(auto-fill,minmax(120px,1fr))', gap: 6, marginTop: 8 }}>
      {visible.map(entry => <button type="button" key={entry.id} disabled={busy || Boolean(choosing)} title={`${entry.name} · ${entry.pack} · ширина ${entry.worldWidth} м`}
        onClick={() => { setChoosing(entry.id); void onChoose(entry).finally(() => setChoosing('')); }}
        style={{ display: 'grid', gap: 4, padding: 6, background: '#171a1d', border: `1px solid ${choosing === entry.id ? '#22c55e' : '#6b5736'}`, borderRadius: 5, textAlign: 'left', contentVisibility: 'auto', containIntrinsicSize: '150px' }}>
        <img src={foundation.libraryThumbnailUrl(entry.id)} alt="" loading="lazy" decoding="async"
          style={{ width: '100%', height: 90, objectFit: 'contain', background: '#0d1217', borderRadius: 4 }} />
        <span style={{ fontSize: 12, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{choosing === entry.id ? 'Подготовка…' : entry.name}</span>
      </button>)}
      {index && visible.length === 0 && <p>Ничего не найдено.</p>}
    </div>
  </details>;
}
