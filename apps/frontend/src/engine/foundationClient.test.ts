import { describe, expect, it, vi } from 'vitest';
import { validateContract, notifyNativePreload, subscribeNativeCancel, notifyNativeStartup, subscribeEditorStartup } from './foundationClient';
import { readFileSync } from 'node:fs';

describe('foundation wire contract', () => {
  it('reads C# reserialization of the JS fixture without losing wire fields', () => {
    const input = JSON.parse(readFileSync(new URL('../../../../engine/tests/fixtures/foundation-command.json', import.meta.url), 'utf8'));
    const output = JSON.parse(readFileSync(new URL('../../../../engine/tests/fixtures/foundation-roundtrip.json', import.meta.url), 'utf8'));
    validateContract('EditorCommand', output);
    expect(output).toEqual(input);
  });
  const command = { protocolVersion: 1, commandId: 'cmd-ts', projectId: 'project-test', expectedRevision: 0, type: 'editor.batch', operations: [
    { type: 'project.rename', name: 'Деревня', width: null, depth: null, assetId: null },
  ] };
  it('retains required nullable fields and Russian strings across JSON', () => {
    expect(() => validateContract('EditorCommand', JSON.parse(JSON.stringify(command)))).not.toThrow();
  });
  it.each([0, null, 'EDITOR.BATCH', 'unknown'])('rejects invalid discriminator %s', type => {
    expect(() => validateContract('EditorCommand', { ...command, type })).toThrow();
  });
  it('rejects missing fields, unknown fields and nonfinite revision', () => {
    const { operations: _operations, ...missing } = command;
    expect(() => validateContract('EditorCommand', missing)).toThrow();
    expect(() => validateContract('EditorCommand', { ...command, unknown: true })).toThrow();
    expect(() => validateContract('EditorCommand', { ...command, expectedRevision: NaN })).toThrow();
  });
  it('rejects incompatible schema and bounds without coercion', () => {
    expect(() => validateContract('NewProjectRequest', { name: 'Мир', width: -1, depth: 64 })).toThrow();
    expect(() => validateContract('NewProjectRequest', { name: 'Мир', width: '64', depth: 64 })).toThrow();
  });
});

it('preloads the sprite in the native viewport and cleans up right-click cancellation subscription', () => {
  const postMessage = vi.fn(), addEventListener = vi.fn(), removeEventListener = vi.fn();
  vi.stubGlobal('window', { chrome: { webview: { postMessage, addEventListener, removeEventListener } } });
  try {
    notifyNativePreload('tree-atlas');
    expect(postMessage).toHaveBeenCalledWith({ type: 'editor.preload', assetId: 'tree-atlas' });
    const cancel = vi.fn(); const unsubscribe = subscribeNativeCancel(cancel);
    const listener = addEventListener.mock.calls[0][1];
    listener({ data: { type: 'viewport.select' } });
    expect(cancel).not.toHaveBeenCalled();
    listener({ data: { type: 'viewport.cancel' } });
    expect(cancel).toHaveBeenCalledTimes(1);
    unsubscribe(); expect(removeEventListener).toHaveBeenCalledWith('message', listener);
  } finally { vi.unstubAllGlobals(); }
});

it('keeps startup gated until the native renderer confirms readiness and supports retry', () => {
  const postMessage = vi.fn(), addEventListener = vi.fn(), removeEventListener = vi.fn();
  vi.stubGlobal('window', { chrome: { webview: { postMessage, addEventListener, removeEventListener } } });
  try {
    expect(notifyNativeStartup({ stage: 'Загрузка спрайтов', completed: 3, total: 20, ready: false })).toBe(true);
    expect(postMessage).toHaveBeenCalledWith({ type: 'editor.startup', stage: 'Загрузка спрайтов', completed: 3, total: 20, ready: false });
    const ready = vi.fn(), retry = vi.fn(); const off = subscribeEditorStartup(ready, retry);
    const listener = addEventListener.mock.calls[0][1];
    listener({ data: { type: 'editor.preload' } }); expect(ready).not.toHaveBeenCalled();
    listener({ data: { type: 'editor.ready' } }); expect(ready).toHaveBeenCalledOnce();
    listener({ data: { type: 'startup.retry' } }); expect(retry).toHaveBeenCalledOnce();
    off(); expect(removeEventListener).toHaveBeenCalledWith('message', listener);
  } finally { vi.unstubAllGlobals(); }
});
