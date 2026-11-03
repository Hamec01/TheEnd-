import { describe, expect, it, vi } from 'vitest';
import { EditorSourceGuard } from './editorSourceGuard';

describe('editor source write authorization', () => {
  it('never authorizes fallback writes during an outage, then permits only the recovered source', async () => {
    const guard = new EditorSourceGuard();
    const write = vi.fn();
    const attempt = guard.beginLoad();
    const failedRead = Promise.reject(new Error('offline'));
    await failedRead.catch(() => guard.failLoad(attempt));
    const save = (data: string) => { const epoch = guard.saveEpoch; if (epoch !== null && guard.canSave(epoch)) write(data); };
    save('fallback');
    expect(write).not.toHaveBeenCalled();
    expect(guard.state).toBe('error');
    const retry = guard.beginLoad();
    save('fallback while retrying');
    let loaded = '';
    guard.commitLoad(retry, () => { loaded = 'actual-source'; });
    save(loaded);
    expect(write.mock.calls).toEqual([['actual-source']]);
  });

  it('does not apply an obsolete read or failure after a newer load completed', () => {
    const guard = new EditorSourceGuard();
    const oldRead = guard.beginLoad();
    const latestRead = guard.beginLoad();
    const apply = vi.fn();
    expect(guard.commitLoad(latestRead, apply)).toBe(true);
    expect(guard.commitLoad(oldRead, apply)).toBe(false);
    expect(guard.failLoad(oldRead)).toBe(false);
    expect(apply).toHaveBeenCalledTimes(1);
    expect(guard.state).toBe('ready');
  });

  it('revokes queued write permits across reload and unmount', () => {
    const guard = new EditorSourceGuard();
    const first = guard.beginLoad();
    guard.commitLoad(first, () => undefined);
    const queuedPermit = guard.saveEpoch!;
    const next = guard.beginLoad();
    expect(guard.canSave(queuedPermit)).toBe(false);
    guard.commitLoad(next, () => undefined);
    expect(guard.canSave(queuedPermit)).toBe(false);
    guard.invalidate();
    expect(guard.saveEpoch).toBeNull();
    expect(guard.commitLoad(next, vi.fn())).toBe(false);
  });

  it('does not authorize writes when applying loaded data fails', () => {
    const guard = new EditorSourceGuard();
    const attempt = guard.beginLoad();
    expect(() => guard.commitLoad(attempt, () => { throw new Error('invalid source'); })).toThrow();
    guard.failLoad(attempt);
    expect(guard.saveEpoch).toBeNull();
  });
});
