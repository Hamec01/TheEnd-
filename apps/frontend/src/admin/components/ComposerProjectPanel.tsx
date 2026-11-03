import { yieldBrowserTask } from '../../engine/browserTask';
import { useCallback, useEffect, useRef, useState } from 'react';
import { notifyNativePreload, foundation, notifyNativeComposerShow } from '../../engine/foundationClient';
import type { AssetRef, ComposerImportReceipt, ProjectSnapshot } from '../../engine/generated/foundation';

const COMPOSER_URL = String(import.meta.env.VITE_ASSET_COMPOSER_URL ?? 'http://127.0.0.1:5175').replace(/\/$/, '');
const COMPOSER_ORIGIN = new URL(COMPOSER_URL).origin;

export type ComposerSource = { projectId: string; kind: 'entity' | 'item' | 'artwork'; assetId: string; revision: string; name?: string; placementKind?: 'object' | 'npc' };
type ComposerAsset = { revision?: string; ref: { kind: 'entity' | 'item' | 'artwork'; id: string }; name: string; category: 'character' | 'equipment' | 'environment' | 'artwork'; tags: string[]; builtIn: boolean };
type ComposerCatalog = { projectId: string; revision: string; assets: ComposerAsset[] };
type PendingOpen = { source: ComposerSource; exportAfterOpen: boolean };
const CATALOG_CACHE = 'theend.composer.catalog.v1';
const THUMBNAIL_CACHE = 'theend.composer.thumbnails.v1';
type ThumbnailCache = { projectId: string; assets: Record<string, { revision: string; value: string | null }> };
function cachedThumbnails(): ThumbnailCache {
  try { const value = JSON.parse(localStorage.getItem(THUMBNAIL_CACHE) ?? 'null'); if (value && typeof value.projectId === 'string' && value.assets && typeof value.assets === 'object') return value; } catch { }
  return { projectId: '', assets: {} };
}
const CATEGORY_LABELS: Record<ComposerAsset['category'], string> = { character: 'Персонажи', environment: 'Окружение', equipment: 'Экипировка', artwork: 'Рисунки' };

function cachedCatalog(): ComposerCatalog | null {
  try {
    const value = JSON.parse(localStorage.getItem(CATALOG_CACHE) ?? 'null') as ComposerCatalog | null;
    return value && typeof value.projectId === 'string' && Array.isArray(value.assets) ? value : null;
  } catch { return null; }
}
export function openComposerSource(source: ComposerSource): void {
  window.dispatchEvent(new CustomEvent<ComposerSource>('theend:composer-open', { detail: source }));
}

function AssetPreview({ asset, value, known, request }: {
  asset: ComposerAsset; value: string | null | undefined; known: boolean; request: (asset: ComposerAsset) => void;
}) {
  const root = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const element = root.current; if (!element || known) return;
    const observer = new IntersectionObserver(entries => {
      if (entries.some(entry => entry.isIntersecting)) { request(asset); observer.disconnect(); }
    }, { rootMargin: '500px' });
    observer.observe(element); return () => observer.disconnect();
  }, [asset, known, request]);
  return <div ref={root} style={{ height: 104, display: 'grid', placeItems: 'center', overflow: 'hidden', borderRadius: 4, background: '#0d1217' }}>
    {value
      ? <img src={value} alt={`Предпросмотр: ${asset.name}`} loading="lazy" decoding="async" style={{ width: 96, height: 96, objectFit: 'contain', imageRendering: 'auto' }} />
      : known ? <small style={{ opacity: .65 }}>У ассета нет готового изображения</small>
        : <small style={{ opacity: .65 }}>Подготовка превью…</small>}
  </div>;
}

type ComposerMessage = {
  channel?: string;
  type?: string;
  requestId?: string;
  message?: string;
  source?: ComposerSource;
  data?: ArrayBuffer;
  projectId?: string;
  revision?: string;
  assets?: ComposerAsset[];
  ref?: ComposerAsset['ref'];
  thumbnails?: Array<{ key: string; dataUrl: string | null }>;
  completed?: number;
  total?: number;
};

export function ComposerProjectPanel({ snapshot, onImported, onError, onPreparation }: {
  snapshot: ProjectSnapshot;
  onPreparation?: (state: { stage: string; completed: number; total: number; ready: boolean; error?: string }) => void;
  onImported: (next: ProjectSnapshot, asset: AssetRef, receipt: ComposerImportReceipt, label: string, source: ComposerSource, selectForPlacement: boolean, prepareOnly?: boolean) => void | Promise<void>;
  onError: (message: string) => void;
}) {
  const composerWindow = useRef<Window | null>(null);
  const connected = useRef(false);
  const pendingOpen = useRef<PendingOpen | null>(null);
  const automaticExportRequest = useRef('');
  const placementExports = useRef(new Set<string>());
  const catalogRequest = useRef('');
  const catalogRevision = useRef('');
  const latest = useRef(snapshot);
  const importedHandler = useRef(onImported);
  const errorHandler = useRef(onError);
  const handshakeRequest = useRef('');
  const handledExports = useRef(new Set<string>());
  const preparationRequest = useRef('');
  const preparationQueue = useRef<ComposerAsset[]>([]);
  const pendingChoice = useRef<string | null>(null);
  const choiceEpoch = useRef(0);
  const preparationPaused = useRef(false);
  const catalogRef = useRef<ComposerCatalog | null>(null);
  const pumpRef = useRef<() => void>(() => {});
  const [initialThumbnailCache] = useState(cachedThumbnails);
  const thumbnailCache = useRef<ThumbnailCache>(initialThumbnailCache);
  const [preparing, setPreparing] = useState('');
  const preparationHandler = useRef(onPreparation);
  preparationHandler.current = onPreparation;
  const preparationTotal = useRef(0);
  const preparationFailed = useRef(false);
  const progress = (stage: string, ready = false, error?: string) => preparationHandler.current?.({
    stage, completed: Math.max(0, preparationTotal.current - preparationQueue.current.length - (preparationRequest.current ? 1 : 0)),
    total: preparationTotal.current, ready, error,
  });
  const reusableAsset = (asset: ComposerAsset) => {
    const source = catalogRef.current; const current = latest.current;
    const receipt = source && current.project.composerImports?.find(item => item.sourceProjectId === source.projectId && item.sourceKind === asset.ref.kind && item.sourceAssetId === asset.ref.id && item.sourceRevision === (asset.revision ?? source.revision));
    const image = receipt && current.project.assets.find(item => item.id === receipt.atlasAssetId);
    return receipt && image ? { receipt, image } : null;
  };
  pumpRef.current = () => {
    if (!connected.current || preparationRequest.current || preparationPaused.current || preparationFailed.current || !composerWindow.current) return;
    const queue = preparationQueue.current;
    const choice = pendingChoice.current;
    if (choice) {
      const index = queue.findIndex(a => `${a.ref.kind}:${a.ref.id}` === choice);
      if (index > 0) queue.unshift(...queue.splice(index, 1));
    }
    let asset = queue.shift();
    while (asset && reusableAsset(asset)) { notifyNativePreload(reusableAsset(asset)!.image.id); asset = queue.shift(); }
    if (!asset) {
      setPreparing('');
      if (pendingThumbnails.current.size || thumbnailRequest.current || thumbnailTimer.current !== null) { progress('Загрузка миниатюр спрайтов'); return; }
      if (!preparationFailed.current) { try { localStorage.setItem(THUMBNAIL_CACHE, JSON.stringify(thumbnailCache.current)); } catch { } progress('Загрузка спрайтов на видеокарту', true); }
      return;
    }
    const requestId = crypto.randomUUID(); preparationRequest.current = requestId;
    setPreparing(asset.name); progress(`Загрузка спрайтов: ${asset.name}`);
    composerWindow.current.postMessage({ channel: 'theend.composer.v1', type: 'asset.export', requestId, ref: asset.ref }, COMPOSER_ORIGIN);
  };
  const requestedThumbnails = useRef(new Set<string>());
  const pendingThumbnails = useRef(new Map<string, ComposerAsset['ref']>());
  const thumbnailTimer = useRef<number | null>(null);
  const thumbnailRequest = useRef('');
  const [connection, setConnection] = useState('Сканирование библиотеки Asset Composer…');
  const [importing, setImporting] = useState(false);
  const [catalog, setCatalog] = useState<ComposerCatalog | null>(cachedCatalog);
  const [query, setQuery] = useState('');
  const [category, setCategory] = useState<ComposerAsset['category']>('environment');
  const [thumbnails, setThumbnails] = useState<Record<string, string | null>>({});
  const [previewProgress, setPreviewProgress] = useState({ completed: 0, total: 0 });

  const flushThumbnailQueue = useCallback(() => {
    if (thumbnailRequest.current || thumbnailTimer.current !== null || !pendingThumbnails.current.size) return;
    thumbnailTimer.current = window.setTimeout(() => {
      thumbnailTimer.current = null;
      if (!connected.current || !composerWindow.current) return;
      const entries = [...pendingThumbnails.current.entries()].slice(0, 12);
      if (!entries.length) return;
      for (const [key] of entries) pendingThumbnails.current.delete(key);
      const requestId = crypto.randomUUID(); thumbnailRequest.current = requestId;
      setPreviewProgress({ completed: 0, total: entries.length });
      composerWindow.current.postMessage({ channel: 'theend.composer.v1', type: 'thumbnail.list', requestId,
        refs: entries.map(([, ref]) => ref) }, COMPOSER_ORIGIN);
    }, 80);
  }, []);

  useEffect(() => {
    const cancel = () => { choiceEpoch.current++; pendingChoice.current = null; placementExports.current.clear(); preparationPaused.current = false; pumpRef.current(); };
    const retry = () => { preparationFailed.current = false; preparationPaused.current = false; refreshCatalog(); };
    window.addEventListener('theend:preparation-retry', retry);
    window.addEventListener('theend:placement-cancel', cancel);
    return () => { window.removeEventListener('theend:placement-cancel', cancel); window.removeEventListener('theend:preparation-retry', retry); };
  }, []);
  useEffect(() => { latest.current = snapshot; importedHandler.current = onImported; errorHandler.current = onError; }, [snapshot, onImported, onError]);
  useEffect(() => {
    const listener = (event: MessageEvent<ComposerMessage>) => {
      if (event.origin !== COMPOSER_ORIGIN || event.source !== composerWindow.current || event.data?.channel !== 'theend.composer.v1') return;
      const message = event.data;
      if (typeof message.requestId !== 'string' || message.requestId.length === 0) return;
      if (message.type === 'bridge.ready') {
        connected.current = false; setConnection('Подключение…'); handshakeRequest.current = crypto.randomUUID();
        composerWindow.current?.postMessage({ channel: 'theend.composer.v1', type: 'handshake', requestId: handshakeRequest.current }, COMPOSER_ORIGIN);
        return;
      }
      if (message.type === 'handshake.result' && message.requestId === handshakeRequest.current) {
        connected.current = true; progress('Загрузка каталога спрайтов'); setConnection('Asset Composer подключён. Получение каталога…');
        catalogRequest.current = crypto.randomUUID();
        composerWindow.current?.postMessage({ channel: 'theend.composer.v1', type: 'catalog.list', requestId: catalogRequest.current }, COMPOSER_ORIGIN);
        if (pendingOpen.current) {
          const pending = pendingOpen.current; pendingOpen.current = null;
          const requestId = crypto.randomUUID();
          if (pending.exportAfterOpen) automaticExportRequest.current = requestId;
          composerWindow.current?.postMessage({ channel: 'theend.composer.v1', type: 'asset.open', requestId,
            ref: { kind: pending.source.kind, id: pending.source.assetId } }, COMPOSER_ORIGIN);
        }
      }
      if (((message.type === 'catalog.result' && message.requestId === catalogRequest.current) || message.type === 'catalog.changed') &&
          typeof message.projectId === 'string' && typeof message.revision === 'string' && Array.isArray(message.assets)) {
        const next = { projectId: message.projectId, revision: message.revision, assets: message.assets };
        if (catalogRevision.current !== next.revision) {
          catalogRevision.current = next.revision; requestedThumbnails.current.clear(); pendingThumbnails.current.clear();
          thumbnailRequest.current = '';
          if (thumbnailTimer.current !== null) { window.clearTimeout(thumbnailTimer.current); thumbnailTimer.current = null; }
          setThumbnails({}); setPreviewProgress({ completed: 0, total: 0 });
        }
        if (thumbnailCache.current.projectId !== next.projectId) thumbnailCache.current = { projectId: next.projectId, assets: {} };
        const cached: Record<string, string | null> = {};
        for (const asset of next.assets) {
          const key = `${asset.ref.kind}:${asset.ref.id}`, stored = thumbnailCache.current.assets[key];
          if (stored?.revision === (asset.revision ?? next.revision)) { cached[key] = stored.value; requestedThumbnails.current.add(key); }
        }
        setThumbnails(cached);
        catalogRef.current = next;
        // No bulk export of the whole catalog: ready pack sprites come from the C# disk library,
        // Composer exports an asset only when the author chooses it.
        preparationQueue.current = [];
        for (const asset of next.assets) {
          const key = `${asset.ref.kind}:${asset.ref.id}`;
          if (!requestedThumbnails.current.has(key)) { requestedThumbnails.current.add(key); pendingThumbnails.current.set(key, asset.ref); }
        }
        flushThumbnailQueue();
        preparationTotal.current = preparationQueue.current.length;
        preparationFailed.current = false;
        progress('Загрузка спрайтов');
        setCatalog(next);
        void yieldBrowserTask().then(() => pumpRef.current());
        localStorage.setItem(CATALOG_CACHE, JSON.stringify(next));
        setConnection(`Библиотека готова: ${next.assets.length} ассетов. Изменения Composer подхватываются автоматически.`);
      }
      if (message.type === 'thumbnail.result' && message.requestId === thumbnailRequest.current && Array.isArray(message.thumbnails)) {
        setThumbnails(current => {
          const next = { ...current };
          for (const item of message.thumbnails!) {
            next[item.key] = item.dataUrl;
            const asset = catalogRef.current?.assets.find(asset => `${asset.ref.kind}:${asset.ref.id}` === item.key);
            if (asset) thumbnailCache.current.assets[item.key] = { revision: asset.revision ?? catalogRef.current!.revision, value: item.dataUrl };
          }
          return next;
        });
        if (typeof message.completed === 'number' && typeof message.total === 'number') {
          setPreviewProgress({ completed: message.completed, total: message.total });
          if (message.completed >= message.total) { thumbnailRequest.current = ''; flushThumbnailQueue(); void yieldBrowserTask().then(() => pumpRef.current()); }
        }
      }
      if (message.type === 'asset.opened' && message.requestId === automaticExportRequest.current) {
        automaticExportRequest.current = '';
        const requestId = crypto.randomUUID(); setImporting(true); setConnection('Composer готовит выбранный ассет…');
        placementExports.current.add(requestId);
        composerWindow.current?.postMessage({ channel: 'theend.composer.v1', type: 'selection.export', requestId }, COMPOSER_ORIGIN);
      }
      if (message.type === 'error') {
        setImporting(false); preparationFailed.current = true; progress('Ошибка загрузки спрайтов', false, message.message ?? 'Composer сообщил об ошибке.'); errorHandler.current(message.message ?? 'Composer сообщил об ошибке.');
        if (message.requestId === preparationRequest.current) { preparationRequest.current = ''; void yieldBrowserTask().then(() => pumpRef.current()); }
      }
      if (message.type === 'selection.exported' && message.source && message.data instanceof ArrayBuffer) {
        if (handledExports.current.has(message.requestId)) return;
        handledExports.current.add(message.requestId);
        const background = message.requestId === preparationRequest.current;
        const epoch = choiceEpoch.current;
        const key = `${message.source.kind}:${message.source.assetId}`;
        const selectForPlacement = placementExports.current.delete(message.requestId) || pendingChoice.current === key;
        if (selectForPlacement) { pendingChoice.current = null; preparationPaused.current = true; }
        setImporting(true); setConnection('C# проверяет и сохраняет пакет…');
        void foundation.importComposer(latest.current.project.id, latest.current.project.revision, message.source, message.data).then(next => {
          const receipt = next.project.composerImports?.find(item => item.sourceProjectId === message.source!.projectId && item.sourceKind === message.source!.kind && item.sourceAssetId === message.source!.assetId);
          const asset = receipt && next.project.assets.find(item => item.id === receipt.atlasAssetId);
          if (!receipt || !asset) throw new Error('C# сохранил пакет без ожидаемой ссылки на atlas.');
          latest.current = next;
          return Promise.resolve(importedHandler.current(next, asset, receipt, `${message.source!.kind}:${message.source!.assetId}`, message.source!, selectForPlacement && epoch === choiceEpoch.current, background && (!selectForPlacement || epoch !== choiceEpoch.current))).then(() => {
            setConnection(`Готово в мире: ${message.source!.assetId} · версия ${receipt.importRevision}`);
            composerWindow.current?.postMessage({ channel: 'theend.composer.v1', type: 'import.receipt', requestId: message.requestId,
              gameAssetId: asset.id, importRevision: receipt.importRevision }, COMPOSER_ORIGIN);
          });
        }).catch(error => { preparationFailed.current = true; progress('Ошибка загрузки спрайтов', false, error instanceof Error ? error.message : String(error)); errorHandler.current(error instanceof Error ? error.message : String(error)); setConnection('Импорт отклонён. Предыдущая версия сохранена.'); })
          .finally(() => {
            setImporting(false);
            if (background) { preparationRequest.current = ''; void yieldBrowserTask().then(() => pumpRef.current()); }
          });
      }
    };
    window.addEventListener('message', listener);
    return () => window.removeEventListener('message', listener);
  }, [flushThumbnailQueue]);

  useEffect(() => {
    if (!catalogRef.current) return;
    preparationPaused.current = false; preparationFailed.current = false;
    preparationQueue.current = [];
    preparationTotal.current = preparationQueue.current.length;
    progress('Загрузка спрайтов проекта');
    void yieldBrowserTask().then(() => pumpRef.current());
  }, [snapshot.project.id]);

  function openComposer(source?: ComposerSource, exportAfterOpen = false, background = exportAfterOpen) {
    if (source) pendingOpen.current = { source, exportAfterOpen };
    if (!composerWindow.current || composerWindow.current.closed) {
      connected.current = false;
      composerWindow.current = window.open(`${COMPOSER_URL}/?host=theend&window=1${background ? '&background=1' : ''}`, 'theend-asset-composer', 'popup=yes,width=1280,height=900,resizable=yes,scrollbars=yes');
      if (!composerWindow.current) { errorHandler.current('Не удалось открыть окно Asset Composer.'); return; }
      setConnection(background ? 'Фоновая синхронизация Asset Composer…' : 'Открывается Asset Composer…');
    } else if (source && connected.current) {
      pendingOpen.current = null;
      const requestId = crypto.randomUUID();
      if (exportAfterOpen) automaticExportRequest.current = requestId;
      composerWindow.current.postMessage({ channel: 'theend.composer.v1', type: 'asset.open', requestId, ref: { kind: source.kind, id: source.assetId } }, COMPOSER_ORIGIN);
    }
    if (!background) {
      notifyNativeComposerShow();
      composerWindow.current.focus();
    }
  }
  function showComposer() {
    if (!composerWindow.current || composerWindow.current.closed) { openComposer(undefined, false, false); return; }
    notifyNativeComposerShow(); composerWindow.current.focus();
  }
  useEffect(() => {
    const listener = (event: Event) => {
      const source = (event as CustomEvent<ComposerSource>).detail;
      if (source && ['entity', 'item', 'artwork'].includes(source.kind) && source.assetId) openComposer(source);
    };
    window.addEventListener('theend:composer-open', listener);
    return () => window.removeEventListener('theend:composer-open', listener);
  }, []);
  useEffect(() => {
    progress('Подключение Asset Composer'); openComposer(undefined, false, true);
    const timer = window.setTimeout(() => { if (!catalogRef.current) progress('Нет связи с Asset Composer', false, 'Каталог не получен. Проверьте запуск Asset Composer и повторите загрузку.'); }, 45000);
    return () => window.clearTimeout(timer);
  }, []);

  function sourceFor(asset: ComposerAsset): ComposerSource | null {
    if (!catalog) return null;
    return { projectId: catalog.projectId, revision: asset.revision ?? catalog.revision, kind: asset.ref.kind, assetId: asset.ref.id,
      name: asset.name, placementKind: asset.category === 'character' ? 'npc' : 'object' };
  }
  function refreshCatalog() {
    if (!connected.current) { openComposer(undefined, false, true); return; }
    catalogRequest.current = crypto.randomUUID(); setConnection('Обновление каталога Composer…');
    composerWindow.current?.postMessage({ channel: 'theend.composer.v1', type: 'catalog.list', requestId: catalogRequest.current }, COMPOSER_ORIGIN);
  }
  function chooseAsset(asset: ComposerAsset) {
    const source = sourceFor(asset); if (!source) return;
    choiceEpoch.current++;
    const current = latest.current;
    const ready = reusableAsset(asset);
    if (ready) {
      pendingChoice.current = null; preparationPaused.current = true;
      void Promise.resolve(importedHandler.current(current, ready.image, ready.receipt, `${source.kind}:${source.assetId}`, source, true))
        .catch(error => errorHandler.current(error instanceof Error ? error.message : String(error)));
      return;
    }
    preparationPaused.current = false;
    pendingChoice.current = `${source.kind}:${source.assetId}`;
    if (!preparationQueue.current.some(a => a.ref.kind === asset.ref.kind && a.ref.id === asset.ref.id)) preparationQueue.current.unshift(asset);
    setConnection(`Подготовка ${asset.name}… Следующие выборы используют готовый спрайт.`);
    pumpRef.current();
  }

  const requestThumbnail = useCallback((asset: ComposerAsset) => {
    if (!connected.current || !composerWindow.current) return;
    const key = `${asset.ref.kind}:${asset.ref.id}`;
    if (requestedThumbnails.current.has(key)) return;
    requestedThumbnails.current.add(key); pendingThumbnails.current.set(key, asset.ref);
    flushThumbnailQueue();
  }, [flushThumbnailQueue]);
  const filteredAssets = (catalog?.assets ?? []).filter(asset => asset.category === category &&
    `${asset.name} ${asset.tags.join(' ')}`.toLocaleLowerCase('ru').includes(query.toLocaleLowerCase('ru')));
  const visibleAssets = filteredAssets;
  useEffect(() => () => { if (thumbnailTimer.current !== null) window.clearTimeout(thumbnailTimer.current); }, []);

  return <details open>
    <summary>Персонажи и рисунки Asset Composer · {catalog?.assets.length ?? 0}</summary>
    <p role="status">{connection}</p>
    {preparing && <p>Подготовка библиотеки заранее: {preparing}. Готовые спрайты выбираются сразу.</p>}
    {previewProgress.total > 0 && <p>Миниатюры: {previewProgress.completed} из {previewProgress.total}{previewProgress.completed < previewProgress.total ? ' · фоновая загрузка…' : ' · готовы'}.</p>}
    <p>Каталог загружается автоматически вместе с редактором. Выберите ассет, затем ставьте его левыми кликами по карте. Обычные объекты можно ставить многократно; NPC снимается с курсора после первого размещения.</p>
    <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
      <button type="button" onClick={showComposer}>Редактировать исходники</button>
      <button type="button" onClick={refreshCatalog}>Пересканировать сейчас</button>
    </div>
    {catalog && <>
      <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 5, marginTop: 10 }}>
        {(Object.keys(CATEGORY_LABELS) as ComposerAsset['category'][]).map(item => <button type="button" key={item} aria-pressed={category === item}
          onClick={() => setCategory(item)} style={{ borderColor: category === item ? '#f59e0b' : undefined }}>{CATEGORY_LABELS[item]} · {catalog.assets.filter(asset => asset.category === item).length}</button>)}
      </div>
      <label style={{ display: 'grid', gap: 4, marginTop: 10 }}>Поиск ассета <input value={query} onChange={event => setQuery(event.target.value)} placeholder="дуб, персонаж, меч…" /></label>
      <div style={{ maxHeight: 420, overflow: 'auto', display: 'grid', gap: 10, marginTop: 10 }}>
        {visibleAssets.length > 0 && <section style={{ border: '1px solid #4b5563', borderRadius: 6, padding: 8 }}>
            <strong>{CATEGORY_LABELS[category]} · {filteredAssets.length}</strong>
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill,minmax(185px,1fr))', gap: 6, marginTop: 7 }}>
              {visibleAssets.map(asset => <article key={`${asset.ref.kind}:${asset.ref.id}`} style={{ padding: 7, border: '1px solid #6b5736', borderRadius: 5, background: '#171a1d', contentVisibility: 'auto', containIntrinsicSize: '220px' }}>
                <AssetPreview asset={asset} value={thumbnails[`${asset.ref.kind}:${asset.ref.id}`]}
                  known={Object.hasOwn(thumbnails, `${asset.ref.kind}:${asset.ref.id}`)} request={requestThumbnail} />
                <strong style={{ display: 'block', overflow: 'hidden', textOverflow: 'ellipsis' }} title={asset.name}>{asset.name}</strong>
                <small>{reusableAsset(asset) ? 'Готов к размещению · ' : ''}{asset.builtIn ? 'Готовый каталог' : 'В проекте'}{asset.tags.length ? ` · ${asset.tags.slice(0, 2).join(', ')}` : ''}</small>
                <div style={{ display: 'flex', gap: 5, marginTop: 7 }}>
                  <button type="button" disabled={importing} onClick={() => { const source = sourceFor(asset); if (source) openComposer(source); }}>Открыть</button>
                  <button type="button" onClick={() => chooseAsset(asset)}>Выбрать</button>
                </div>
              </article>)}
            </div>
          </section>}
        {visibleAssets.length === 0 && <p>По запросу ничего не найдено.</p>}
      </div>
    </>}
  </details>;
}
