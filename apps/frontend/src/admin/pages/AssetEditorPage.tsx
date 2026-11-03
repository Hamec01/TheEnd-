import { useEffect, useState } from 'react';

const COMPOSER_URL = String(import.meta.env.VITE_ASSET_COMPOSER_URL ?? 'http://127.0.0.1:5175').replace(/\/$/, '');

/** Embed the existing Composer application; its source/project format stays owned by that editor. */
export function AssetEditorPage() {
  const [connection, setConnection] = useState<'checking' | 'ready' | 'error'>('checking');
  const [retry, setRetry] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    let cancelled = false;
    const timeout = window.setTimeout(() => controller.abort(), 10000);
    setConnection('checking');
    void fetch(COMPOSER_URL, { signal: controller.signal, cache: 'no-store' })
      .then(async response => {
        if (!response.ok || !(await response.text()).includes('Asset Composer IDE')) throw new Error('Wrong service');
        if (!cancelled) setConnection('ready');
      })
      .catch(() => { if (!cancelled) setConnection('error'); })
      .finally(() => window.clearTimeout(timeout));
    return () => { cancelled = true; controller.abort(); window.clearTimeout(timeout); };
  }, [retry]);

  return <section aria-label="Редактор ассетов Asset Composer">
    <div className="card" style={{ marginBottom: 12 }}>
      <p>Asset Composer из E:\vectoreditor — существующий редактор графики и анимаций.</p>
      <p className="muted">Для прямой передачи откройте «Проект мира», раскройте Asset Composer, выберите ассет и нажмите «Использовать в THE END». Atlas, кадры и manifest будут проверены C# и сохранены в проекте автоматически.</p>
      <p className="muted">Встроенный редактор использует отдельный адрес {COMPOSER_URL}. Браузерные черновики с другого адреса автоматически сюда не переносятся — открой сохранённый файл проекта.</p>
      <a href={COMPOSER_URL} target="_blank" rel="noreferrer">Открыть редактор в отдельной вкладке</a>
      <span role="status" style={{ marginLeft: 16 }}>{connection === 'checking' ? 'Подключение…' : connection === 'ready' ? 'Редактор подключён' : 'Редактор недоступен. Запусти THE END Editor/OPEN ZONE EDITOR.cmd.'}</span>
      {connection === 'error' && <button type="button" onClick={() => setRetry(value => value + 1)}>Повторить подключение</button>}
    </div>
    {connection === 'ready' && <iframe title="Asset Composer — редактор ассетов" src={COMPOSER_URL} allow="fullscreen" style={{ display: 'block', width: '100%', height: 'calc(100vh - 220px)', minHeight: 650, border: '1px solid #675636', borderRadius: 8 }} />}
  </section>;
}
