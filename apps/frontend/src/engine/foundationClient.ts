import { foundationSchema } from './generated/foundation';
import type { AssetRef, ContentPackage, DrawList, EditResponse, EditorCommand, GameSave, GameplayDiagnostics, Handshake, LibraryAsset, PlayerInput, LibraryIndex, NewProjectRequest, PlaySnapshot, ProjectListEntry, ProjectSnapshot } from './generated/foundation';

type Schema = { $ref?: string; type?: string | readonly string[]; properties?: Record<string, Schema>; required?: readonly string[]; items?: Schema; enum?: readonly unknown[]; minimum?: number; maximum?: number; minLength?: number; maxLength?: number; minItems?: number; maxItems?: number; pattern?: string };
const definitions = foundationSchema.$defs as unknown as Record<string, Schema>;
export function validateContract(name: string, value: unknown): void {
  function visit(schema: Schema, input: unknown, path: string): void {
    const fail = () => { throw new Error(`Несовместимый контракт: ${path}`); };
    if (schema.$ref) return visit(definitions[schema.$ref.split('/').at(-1)!], input, path);
    const types = typeof schema.type === 'string' ? [schema.type] : schema.type!;
    const type = input === null ? 'null' : Array.isArray(input) ? 'array' : typeof input;
    if (!types.includes(type) && !(type === 'number' && types.includes('integer') && Number.isSafeInteger(input))) fail();
    if (schema.enum && !schema.enum.includes(input)) fail();
    if (input === null) return;
    if (type === 'object') {
      const record = input as Record<string, unknown>;
      if (schema.required?.some(key => !(key in record))) fail();
      for (const [key, child] of Object.entries(record)) {
        if (!schema.properties?.[key]) fail();
        visit(schema.properties![key], child, `${path}.${key}`);
      }
    }
    if (Array.isArray(input)) {
      if (schema.minItems !== undefined && input.length < schema.minItems || schema.maxItems !== undefined && input.length > schema.maxItems) fail();
      input.forEach((child, index) => visit(schema.items!, child, `${path}[${index}]`));
    }
    if (typeof input === 'number' && (!Number.isFinite(input) || schema.minimum !== undefined && input < schema.minimum || schema.maximum !== undefined && input > schema.maximum)) fail();
    if (typeof input === 'string' && (schema.minLength !== undefined && input.length < schema.minLength || schema.maxLength !== undefined && input.length > schema.maxLength || schema.pattern && !new RegExp(schema.pattern).test(input))) fail();
  }
  if (!definitions[name]) throw new Error(`Неизвестная схема ${name}`);
  visit(definitions[name], value, name);
}

const BASE = `${typeof window !== 'undefined' && window.location.port === '5388' ? window.location.origin : 'http://127.0.0.1:5387'}/api/foundation`;
export function notifyNativeProject(projectId: string): void {
  const host = window as Window & { chrome?: { webview?: { postMessage: (message: unknown) => void } } };
  host.chrome?.webview?.postMessage({ type: 'project.selected', projectId });
}
export function notifyNativeSelection(objectId: string): void {
  const host = window as Window & { chrome?: { webview?: { postMessage: (message: unknown) => void } } };
  host.chrome?.webview?.postMessage({ type: 'editor.selection', objectId });
}
export function notifyNativeFocus(objectId: string): void {
  const host = window as Window & { chrome?: { webview?: { postMessage: (message: unknown) => void } } };
  host.chrome?.webview?.postMessage({ type: 'viewport.focus', objectId });
}
export function notifyNativeTool(tool: 'select' | 'terrain' | 'place', material: 'grass' | 'dirt' | 'sand' | 'water' | 'road' | 'erase', radius: number, snap = 0, angleSnap = 15): void {
  const host = window as Window & { chrome?: { webview?: { postMessage: (message: unknown) => void } } };
  host.chrome?.webview?.postMessage({ type: 'editor.tool', tool, material, radius, snap, angleSnap });
}
export function notifyNativeComposerShow(): void {
  const host = window as Window & { chrome?: { webview?: { postMessage: (message: unknown) => void } } };
  host.chrome?.webview?.postMessage({ type: 'composer.show' });
}
export function subscribeNativeSelection(onSelect: (objectId: string) => void): () => void {
  type Message = { data: { type?: string; objectId?: unknown } };
  const host = window as Window & { chrome?: { webview?: { addEventListener: (name: string, callback: (event: Message) => void) => void; removeEventListener: (name: string, callback: (event: Message) => void) => void } } };
  const listener = ({ data }: Message) => { if (data?.type === 'viewport.select' && typeof data.objectId === 'string') onSelect(data.objectId); };
  host.chrome?.webview?.addEventListener('message', listener);
  return () => host.chrome?.webview?.removeEventListener('message', listener);
}
export function subscribeNativeProjectChanged(onChange: (projectId: string, revision: number) => void): () => void {
  type Message = { data: { type?: string; projectId?: unknown; revision?: unknown } };
  const host = window as Window & { chrome?: { webview?: { addEventListener: (name: string, callback: (event: Message) => void) => void; removeEventListener: (name: string, callback: (event: Message) => void) => void } } };
  const listener = ({ data }: Message) => {
    if (data?.type === 'project.changed' && typeof data.projectId === 'string' && typeof data.revision === 'number') onChange(data.projectId, data.revision);
  };
  host.chrome?.webview?.addEventListener('message', listener);
  return () => host.chrome?.webview?.removeEventListener('message', listener);
}
export function subscribeNativePick(onPick: (x: number, z: number) => void): () => void {
  type Message = { data: { type?: string; x?: unknown; z?: unknown } };
  const host = window as Window & { chrome?: { webview?: { addEventListener: (name: string, callback: (event: Message) => void) => void; removeEventListener: (name: string, callback: (event: Message) => void) => void } } };
  const listener = ({ data }: Message) => {
    if (data?.type === 'viewport.pick' && typeof data.x === 'number' && typeof data.z === 'number' && Number.isFinite(data.x) && Number.isFinite(data.z)) onPick(data.x, data.z);
  };
  host.chrome?.webview?.addEventListener('message', listener);
  return () => host.chrome?.webview?.removeEventListener('message', listener);
}
export class FoundationError extends Error { constructor(message: string, public code: string) { super(message); } }
async function request<T>(path: string, schema: string, body?: unknown, binary = false, timeoutMs = 15000): Promise<T> {
  let response: Response;
  try {
    response = await fetch(BASE + path, { method: body === undefined ? 'GET' : 'POST',
      headers: body === undefined ? undefined : { 'Content-Type': binary ? 'application/octet-stream' : 'application/json' },
      body: body === undefined ? undefined : binary ? body as Blob : JSON.stringify(body), signal: AbortSignal.timeout(timeoutMs) });
  } catch (error) {
    // A slow operation is not a lost connection: say which one it is.
    if (error instanceof DOMException && error.name === 'TimeoutError') throw new FoundationError(`C# редактор не ответил за ${Math.round(timeoutMs / 1000)} с. Операция могла продолжиться в фоне — повторите позже.`, 'request.timeout');
    throw new FoundationError('Нет связи с C# редактором. Запустите OPEN WORLD EDITOR (engine/run-project-editor.ps1).', 'connection.failed');
  }
  if (response.status === 413) throw new FoundationError('Файл слишком большой. Подложка должна быть не больше 64 МБ.', 'asset.too_large');
  let value: unknown;
  try { value = await response.json(); }
  catch { throw new FoundationError('Редактор вернул некорректный ответ.', 'response.invalid'); }
  if (!response.ok) {
    validateContract('Diagnostic', value);
    const diagnostic = value as { code: string; message: string };
    throw new FoundationError(diagnostic.message, diagnostic.code);
  }
  if (schema.endsWith('[]')) (value as unknown[]).forEach(entry => validateContract(schema.slice(0, -2), entry));
  else validateContract(schema, value);
  return value as T;
}
export const foundation = {
  library: () => request<LibraryIndex>('/../library', 'LibraryIndex'),
  worldLaw: (projectId: string, revision: number, apply: boolean) => request<{ code: string; path: string; message: string }>(`/projects/${encodeURIComponent(projectId)}/world-law?revision=${revision}&apply=${apply}`, 'Diagnostic', {}, false, 120000),
  input: (sessionId: string, input: PlayerInput) => { validateContract('PlayerInput', input); return request<GameSave>(`/sessions/${encodeURIComponent(sessionId)}/input`, 'GameSave', input); },
  diagnostics: (projectId: string) => request<GameplayDiagnostics>(`/projects/${encodeURIComponent(projectId)}/gameplay-diagnostics`, 'GameplayDiagnostics'),
  markerAsset: (projectId: string, kind: 'arena' | 'spawn' | 'npc' | 'enemy') => request<AssetRef>(`/projects/${encodeURIComponent(projectId)}/marker-asset?kind=${kind}`, 'AssetRef', {}),
  libraryThumbnailUrl: (entryId: string) => `${BASE.replace('/api/foundation', '')}/api/library/${encodeURIComponent(entryId)}/thumbnail`,
  libraryAsset: (projectId: string, entryId: string) => request<LibraryAsset>(`/projects/${encodeURIComponent(projectId)}/library-asset?entryId=${encodeURIComponent(entryId)}`, 'LibraryAsset', {}),
  importComposer: (projectId: string, revision: number, source: { projectId: string; kind: 'entity' | 'item' | 'artwork'; assetId: string; revision: string }, data: ArrayBuffer) => request<ProjectSnapshot>(`/projects/${encodeURIComponent(projectId)}/composer-import?revision=${revision}&sourceProjectId=${encodeURIComponent(source.projectId)}&sourceKind=${source.kind}&sourceAssetId=${encodeURIComponent(source.assetId)}&sourceRevision=${encodeURIComponent(source.revision)}`, 'ProjectSnapshot', new Blob([data], { type: 'application/zip' }), true),
  drawList: (id: string, previewActors: number) => request<DrawList>(`/projects/${id}/draw-list?previewActors=${previewActors}`, 'DrawList'),
  assetUrl: (uri: string) => uri.startsWith('/api/foundation/') ? BASE.replace('/api/foundation', '') + uri : uri,
  handshake: () => request<Handshake>('/handshake', 'Handshake'),
  list: () => request<ProjectListEntry[]>('/projects', 'ProjectListEntry[]'),
  listSaves: () => request<GameSave[]>('/saves', 'GameSave[]'),
  create: (body: NewProjectRequest) => { validateContract('NewProjectRequest', body); return request<ProjectSnapshot>('/projects', 'ProjectSnapshot', body); },
  open: (id: string) => request<ProjectSnapshot>(`/projects/${encodeURIComponent(id)}`, 'ProjectSnapshot'),
  save: (id: string, revision: number) => request<ProjectSnapshot>(`/projects/${id}/save?revision=${revision}`, 'ProjectSnapshot', {}),
  edit: (body: EditorCommand) => { validateContract('EditorCommand', body); return request<EditResponse>('/commands', 'EditResponse', body); },
  reference: (id: string, file: File) => {
    if (file.size > 64 * 1024 * 1024) throw new FoundationError('Подложка должна быть не больше 64 МБ.', 'asset.too_large');
    return request<AssetRef>(`/projects/${id}/reference`, 'AssetRef', file, true);
  },
  referenceUrl: (id: string, revision: number) => `${BASE}/projects/${id}/reference?revision=${revision}`,
  publish: (id: string, revision: number) => request<ContentPackage>(`/projects/${id}/publish?revision=${revision}`, 'ContentPackage', {}, false, 600000),
  play: (id: string) => request<PlaySnapshot>(`/packages/${id}/play`, 'PlaySnapshot', {}, false, 120000),
  pause: (id: string, paused: boolean) => request<GameSave>(`/sessions/${id}/pause?paused=${paused}`, 'GameSave', {}),
  snapshot: (id: string) => request<GameSave>(`/sessions/${id}`, 'GameSave'),
  stop: (id: string) => request<GameSave>(`/sessions/${id}/stop`, 'GameSave', {}),
  saveGame: (id: string) => request<GameSave>(`/sessions/${id}/save`, 'GameSave', {}),
  loadGame: (id: string, packageId: string) => request<PlaySnapshot>(`/saves/${id}/load?packageId=${packageId}`, 'PlaySnapshot', {}, false, 120000),
};

export function subscribeNativeCancel(onCancel: () => void): () => void {
  type Message = { data?: { type?: string } };
  const host = window as Window & { chrome?: { webview?: { addEventListener: (name: string, callback: (event: Message) => void) => void; removeEventListener: (name: string, callback: (event: Message) => void) => void } } };
  const listener = ({ data }: Message) => { if (data?.type === 'viewport.cancel') onCancel(); };
  host.chrome?.webview?.addEventListener('message', listener);
  return () => host.chrome?.webview?.removeEventListener('message', listener);
}

export function notifyNativePreload(assetId: string): void {
  const host = window as Window & { chrome?: { webview?: { postMessage: (message: unknown) => void } } };
  host.chrome?.webview?.postMessage({ type: 'editor.preload', assetId });
}

export type EditorLoading = { stage: string; completed: number; total: number; ready: boolean; error?: string };
export function notifyNativeStartup(state: EditorLoading): boolean {
  const host = window as Window & { chrome?: { webview?: { postMessage: (message: unknown) => void } } };
  if (!host.chrome?.webview) return false;
  host.chrome.webview.postMessage({ type: 'editor.startup', ...state }); return true;
}
export function subscribeEditorStartup(onReady: () => void, onRetry: () => void): () => void {
  type Message = { data?: { type?: string } };
  const host = window as Window & { chrome?: { webview?: { addEventListener: (name: string, callback: (event: Message) => void) => void; removeEventListener: (name: string, callback: (event: Message) => void) => void } } };
  const listener = ({ data }: Message) => { if (data?.type === 'editor.ready') onReady(); if (data?.type === 'startup.retry') onRetry(); };
  host.chrome?.webview?.addEventListener('message', listener);
  return () => host.chrome?.webview?.removeEventListener('message', listener);
}

/** Native viewport switches to Play for this session (C# draws, React only shows HUD). */
export function notifyNativePlay(sessionId: string | null): boolean {
  const host = window as Window & { chrome?: { webview?: { postMessage: (message: unknown) => void } } };
  if (!host.chrome?.webview) return false;
  host.chrome.webview.postMessage(sessionId ? { type: 'play.attach', sessionId } : { type: 'play.detach' }); return true;
}
