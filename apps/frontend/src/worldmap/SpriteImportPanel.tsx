import { useState } from 'react';
import './spriteImport.css';

type Sprite = { id: string; name: string; sourceRect: [number, number, number, number]; pivot: [number, number]; pixelsPerUnit: number; role: 'prop' | 'surface'; collision: null };
type Manifest = { schemaVersion: 1; kind: 'theend.sprite-package'; coordinateSystem: 'top-left-y-down'; source: { file: string; pixelSha256: string; width: number; height: number }; sprites: Sprite[] };
type Analysis = { manifest: Manifest; imageBase64: string; warnings: string[] };
const API = 'http://127.0.0.1:5387/api/editor/sprites';

function readBase64(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).split(',')[1]);
    reader.onerror = () => reject(new Error('Не удалось прочитать файл.'));
    reader.readAsDataURL(file);
  });
}

export function SpriteImportPanel() {
  const [image, setImage] = useState('');
  const [result, setResult] = useState<Analysis | null>(null);
  const [selected, setSelected] = useState(0);
  const [mode, setMode] = useState('auto');
  const [cellWidth, setCellWidth] = useState(64);
  const [cellHeight, setCellHeight] = useState(64);
  const [offsetX, setOffsetX] = useState(0);
  const [offsetY, setOffsetY] = useState(0);
  const [spacing, setSpacing] = useState(0);
  const [threshold, setThreshold] = useState(8);
  const [minimum, setMinimum] = useState(4);
  const [includeEmpty, setIncludeEmpty] = useState(false);
  const [busy, setBusy] = useState(false);
  const [status, setStatus] = useState('Импортируйте изображение или ранее экспортированный ZIP. Изменения сохраняются при экспорте пакета.');
  const active = result?.manifest.sprites[selected];

  async function request(operation: string, payload: object) {
    const response = await fetch(`${API}/${operation}`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload), signal: AbortSignal.timeout(55000) });
    if (!response.ok) {
      const problem = await response.json().catch(() => null) as { error?: string } | null;
      throw new Error(problem?.error ?? `Служба спрайтов: HTTP ${response.status}`);
    }
    return response;
  }
  function report(error: unknown) {
    setStatus(error instanceof TypeError ? 'Служба C# недоступна. Запустите engine/start-editor-bridge.cmd (Python + Pillow).' : error instanceof Error ? error.message : 'Ошибка обработки спрайтов.');
  }
  async function analyze(encoded: string) {
    const response = await request('analyze', { imageBase64: encoded, mode, cellWidth, cellHeight, offsetX, offsetY, spacing, alphaThreshold: threshold, minArea: minimum, includeEmpty });
    accept(await response.json() as Analysis);
  }
  function accept(next: Analysis) {
    if (next.manifest?.kind !== 'theend.sprite-package' || !Array.isArray(next.manifest.sprites)) throw new Error('Неизвестный ответ службы спрайтов.');
    setResult(next); setImage(next.imageBase64); setSelected(0);
    setStatus(`Кадров: ${next.manifest.sprites.length}. Проверьте рамки и pivot, затем экспортируйте пакет.`);
  }
  async function load(file?: File) {
    if (!file) return;
    const isPackage = /\.zip$/i.test(file.name);
    if (file.size > (isPackage ? 48 : 5) * 1024 * 1024) { setStatus(isPackage ? 'Лимит ZIP — 48 МиБ.' : 'Лимит изображения — 5 МиБ.'); return; }
    setBusy(true);
    try {
      const encoded = await readBase64(file);
      if (isPackage) accept(await (await request('import', { packageBase64: encoded })).json() as Analysis);
      else await analyze(encoded);
    } catch (error) { report(error); } finally { setBusy(false); }
  }
  function update(patch: Partial<Sprite>) {
    setResult(previous => previous ? { ...previous, manifest: { ...previous.manifest, sprites: previous.manifest.sprites.map((sprite, index) => index === selected ? { ...sprite, ...patch } : sprite) } } : previous);
  }
  async function exportPackage() {
    if (!result) return;
    setBusy(true);
    try {
      const response = await request('export', { imageBase64: image, manifest: result.manifest });
      const url = URL.createObjectURL(await response.blob());
      const anchor = document.createElement('a'); anchor.href = url; anchor.download = 'theend-sprites.zip';
      document.body.append(anchor); anchor.click(); anchor.remove();
      window.setTimeout(() => URL.revokeObjectURL(url), 1000);
      setStatus('Пакет скачан: source.png, frames/, manifest.json и каталог C#. Исходник и рамки сохранены; коллизии не назначены.');
    } catch (error) { report(error); } finally { setBusy(false); }
  }
  return <section className="sprite-import" aria-label="Импорт и экспорт спрайтов">
    <p className="muted">PNG / WebP / JPEG → нарезка → проверка рамок → пакет спрайтов. До 5 МиБ, 16 млн пикселей. Для анимаций используйте одинаковые клетки; автоопределение находит отдельные острова прозрачности.</p>
    <fieldset disabled={busy} className="sprite-import-controls">
      <legend>Источник и нарезка</legend>
      <label>Изображение или пакет ZIP<input type="file" accept="image/png,image/webp,image/jpeg,.zip" onChange={event => { void load(event.target.files?.[0]); event.target.value = ''; }} /></label>
      <label>Режим<select value={mode} onChange={event => setMode(event.target.value)}><option value="auto">Авто: по прозрачности</option><option value="grid">Сетка</option><option value="single">Один спрайт целиком</option></select></label>
      {mode === 'grid' && <>
        <label>Ширина клетки<input type="number" min={1} value={cellWidth} onChange={event => setCellWidth(Number(event.target.value))} /></label>
        <label>Высота клетки<input type="number" min={1} value={cellHeight} onChange={event => setCellHeight(Number(event.target.value))} /></label>
        <label>Отступ X<input type="number" min={0} value={offsetX} onChange={event => setOffsetX(Number(event.target.value))} /></label>
        <label>Отступ Y<input type="number" min={0} value={offsetY} onChange={event => setOffsetY(Number(event.target.value))} /></label>
        <label>Промежуток<input type="number" min={0} value={spacing} onChange={event => setSpacing(Number(event.target.value))} /></label>
        <label><input type="checkbox" checked={includeEmpty} onChange={event => setIncludeEmpty(event.target.checked)} />Включать пустые кадры</label>
      </>}
      <label>Порог alpha<input type="number" min={0} max={254} value={threshold} onChange={event => setThreshold(Number(event.target.value))} /></label>
      <label>Мин. площадь острова (px)<input type="number" min={1} value={minimum} onChange={event => setMinimum(Number(event.target.value))} /></label>
      <button type="button" disabled={!image} onClick={async () => { setBusy(true); try { await analyze(image); } catch (error) { report(error); } finally { setBusy(false); } }}>Перенарезать (заменит рамки)</button>
      <button type="button" disabled={!result?.manifest.sprites.length} onClick={() => { void exportPackage(); }}>Экспорт PNG + JSON + ZIP</button>
    </fieldset>
    <p role="status" aria-live="polite">{busy ? 'Обработка спрайтов…' : status}</p>
    {result && <>
      {result.warnings.map(warning => <p className="muted" key={warning}>{warning}</p>)}
      <div className="sprite-import-workspace">
        <svg className="sprite-import-preview" viewBox={`0 0 ${result.manifest.source.width} ${result.manifest.source.height}`} role="img" aria-label="Спрайт-лист с рамками нарезки и точкой pivot">
          <image href={`data:image/png;base64,${image}`} width={result.manifest.source.width} height={result.manifest.source.height} />
          {result.manifest.sprites.map((sprite, index) => <rect key={sprite.id} x={sprite.sourceRect[0]} y={sprite.sourceRect[1]} width={sprite.sourceRect[2]} height={sprite.sourceRect[3]} fill="transparent" stroke={index === selected ? '#fff066' : '#62d5eb'} strokeWidth={index === selected ? 3 : 1} vectorEffect="non-scaling-stroke" onClick={() => setSelected(index)}><title>{sprite.name}</title></rect>)}
          {active && <circle cx={active.sourceRect[0] + active.sourceRect[2] * active.pivot[0]} cy={active.sourceRect[1] + active.sourceRect[3] * active.pivot[1]} r={Math.max(result.manifest.source.width, result.manifest.source.height) / 160} fill="#ff4275" />}
        </svg>
        <fieldset disabled={busy} className="sprite-import-inspector">
          <legend>Кадр и масштаб</legend>
          <label>Кадры<select size={8} value={active?.id ?? ''} onChange={event => setSelected(result.manifest.sprites.findIndex(sprite => sprite.id === event.target.value))}>{result.manifest.sprites.map(sprite => <option value={sprite.id} key={sprite.id}>{sprite.name}</option>)}</select></label>
          {active && <>
            <svg className="sprite-import-frame" viewBox={active.sourceRect.join(' ')} role="img" aria-label={`Предпросмотр кадра ${active.name}`}><image href={`data:image/png;base64,${image}`} width={result.manifest.source.width} height={result.manifest.source.height} /></svg>
            <label>Имя<input maxLength={128} value={active.name} onChange={event => update({ name: event.target.value })} /></label>
            {(['X', 'Y', 'Ширина', 'Высота'] as const).map((name, index) => <label key={name}>{name} (px)<input type="number" min={index < 2 ? 0 : 1} value={active.sourceRect[index]} onChange={event => { const rect: Sprite['sourceRect'] = [...active.sourceRect]; rect[index] = Number(event.target.value); update({ sourceRect: rect }); }} /></label>)}
            {(['Pivot X', 'Pivot Y'] as const).map((name, index) => <label key={name}>{name}<input type="number" min={0} max={1} step={0.01} value={active.pivot[index]} onChange={event => { const pivot: Sprite['pivot'] = [...active.pivot]; pivot[index] = Number(event.target.value); update({ pivot }); }} /></label>)}
            <label>Пикселей на единицу мира<input type="number" min={0.01} step={1} value={active.pixelsPerUnit} onChange={event => update({ pixelsPerUnit: Number(event.target.value) })} /></label>
            <label>Тип<select value={active.role} onChange={event => update({ role: event.target.value as Sprite['role'] })}><option value="prop">Объект</option><option value="surface">Поверхность</option></select></label>
            <button type="button" onClick={() => { setResult({ ...result, manifest: { ...result.manifest, sprites: result.manifest.sprites.filter((_, index) => index !== selected) } }); setSelected(0); }}>Удалить рамку</button>
          </>}
          <button type="button" disabled={result.manifest.sprites.length >= 2048} onClick={() => { const sprite: Sprite = { id: `sprite-${crypto.randomUUID()}`, name: 'new_sprite', sourceRect: [0, 0, Math.min(64, result.manifest.source.width), Math.min(64, result.manifest.source.height)], pivot: [0.5, 1], pixelsPerUnit: 32, role: 'prop', collision: null }; setResult({ ...result, manifest: { ...result.manifest, sprites: [...result.manifest.sprites, sprite] } }); setSelected(result.manifest.sprites.length); }}>Добавить рамку вручную</button>
        </fieldset>
      </div>
      <p className="muted">Начало координат — сверху слева. Pivot 0.5 / 1 — у ног. Размер кадра сохраняется без обрезки пустоты. Этот модуль готовит ассеты; подключение пакета к кисти карты и редактирование коллизий — следующие этапы.</p>
    </>}
  </section>;
}
