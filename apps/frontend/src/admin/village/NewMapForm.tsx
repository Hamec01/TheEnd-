import { useState } from 'react';

export interface NewMapOptions { name: string; width: number; depth: number; ground: string }
export function NewMapForm({ busy, replacing, onCreate, onExample, onCancel }: {
  busy: boolean; replacing: boolean; onCreate: (options: NewMapOptions) => void; onExample: () => void; onCancel: () => void;
}) {
  const [options, setOptions] = useState<NewMapOptions>({ name: 'Новая карта', width: 48, depth: 36, ground: 'grass' });
  const valid = options.name.trim().length > 0 && [options.width, options.depth].every(n => Number.isInteger(n) && n >= 24 && n <= 96);
  return <form className="village-new-map" onSubmit={e => { e.preventDefault(); if (valid && !busy) onCreate({ ...options, name: options.name.trim() }); }}>
    <div><span className="village-kicker">1 · ОСНОВА КАРТЫ</span><h3>Создать свою карту</h3><p>Задайте размер. Затем расставьте окружение и NPC из библиотеки и настройте их в инспекторе.</p></div>
    <label>Название карты<input value={options.name} maxLength={100} onChange={e => setOptions(o => ({ ...o, name: e.target.value }))} /></label>
    <div className="village-size"><label>Ширина карты<input type="number" min={24} max={96} value={options.width} onChange={e => setOptions(o => ({ ...o, width: Number(e.target.value) }))} /></label><label>Высота карты<input type="number" min={24} max={96} value={options.depth} onChange={e => setOptions(o => ({ ...o, depth: Number(e.target.value) }))} /></label></div>
    <label>Начальная поверхность<select value={options.ground} onChange={e => setOptions(o => ({ ...o, ground: e.target.value }))}><option value="grass">Луг</option><option value="sand">Песок</option><option value="path">Земля</option></select></label>
    <small>Размер в мировых единицах, без обязательной привязки объектов к сетке. Локальная сцена пока ограничена 96 × 96; большой мир потребует потоковой загрузки участков.</small>
    {replacing && <p>Текущая карта останется в истории отмены. Сохраните её в файл, если хотите хранить отдельно.</p>}
    <div className="village-toolbar"><button disabled={busy || !valid} type="submit">Создать пустую карту</button><button disabled={busy} type="button" onClick={onExample}>Открыть пример деревни</button>{replacing && <button type="button" onClick={onCancel}>Отмена</button>}</div>
  </form>;
}
