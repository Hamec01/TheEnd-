import { useState } from 'react';
import type { PaintedRegion, WorldMapZone } from './zoneEditorTypes';
import type { QuestMarkerDefinition } from '../types/quest';

/** Reuse the actual editor data; the C# bridge performs the versioned import. */
export function CSharpMapExportButton({ zones, regions, questMarkers }: {
  zones: WorldMapZone[]; regions: PaintedRegion[]; questMarkers: QuestMarkerDefinition[];
}) {
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState('');
  async function compile() {
    setBusy(true); setMessage('');
    const controller = new AbortController();
    const timeout = window.setTimeout(() => controller.abort(), 15000);
    try {
      const response = await fetch('http://127.0.0.1:5387/api/editor/world/compile', {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, signal: controller.signal,
        body: JSON.stringify({ zones, regions, questMarkers }),
      });
      const result = await response.json();
      if (!response.ok) throw new Error(typeof result.error === 'string' ? result.error : 'C# отклонил карту.');
      if (result.schemaVersion !== 2 || !Array.isArray(result.regions) || !result.legacyArchive) throw new Error('Служба вернула неизвестный формат карты.');
      const blob = new Blob([JSON.stringify(result, null, 2)], { type: 'application/json' });
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a'); link.href = url; link.download = 'theend-editor.world.json';
      document.body.append(link); link.click(); link.remove();
      window.setTimeout(() => URL.revokeObjectURL(url), 1000);
      setMessage('Карта C# скачана. Проходимость перенесена; зоны и маркеры сохранены для следующего этапа.');
    } catch (error) {
      setMessage(error instanceof TypeError || (error instanceof DOMException && error.name === 'AbortError')
        ? 'Служба C# недоступна. Запустите engine/start-editor-bridge.cmd и повторите экспорт.'
        : error instanceof Error ? error.message : 'Не удалось скомпилировать карту.');
    } finally { window.clearTimeout(timeout); setBusy(false); }
  }
  return <span><button type="button" disabled={busy} onClick={() => { void compile(); }}>{busy ? 'Компиляция C#…' : 'Экспорт в C#'}</button>{message && <span role="status" className="muted"> {message}</span>}</span>;
}
