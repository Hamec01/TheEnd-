import { beforeEach, describe, expect, it, vi } from 'vitest';
vi.mock('../services/content/contentApi', () => ({ getWorldMapContent: vi.fn(), saveWorldMapContent: vi.fn() }));
import { getWorldMapContent } from '../services/content/contentApi';
import { loadEditorDataFromBackend } from './zoneEditorStorage';
import { createEmptyZoneDraft, createZoneFromDraft } from './zoneEditorTypes';

describe('authoritative editor source loading', () => {
  const fallback = [createZoneFromDraft(createEmptyZoneDraft())];
  beforeEach(() => vi.resetAllMocks());

  it('preserves an intentionally empty source instead of inserting a default city', async () => {
    vi.mocked(getWorldMapContent).mockResolvedValue({ zones: [], regions: [], questMarkers: [] });
    expect(await loadEditorDataFromBackend(fallback, { fallbackToInitialZones: false })).toEqual({ zones: [], regions: [], questMarkers: [] });
  });

  it('does not insert fallback zones into a source containing only painted regions', async () => {
    const regions = [{ id: 'river', name: 'river', type: 'water' as const, cells: [{ x: 1, y: 2 }] }];
    vi.mocked(getWorldMapContent).mockResolvedValue({ zones: [], regions });
    expect(await loadEditorDataFromBackend(fallback, { fallbackToInitialZones: false })).toEqual({ zones: [], regions, questMarkers: [] });
  });

  it('rejects malformed collection payloads and propagates network failure', async () => {
    vi.mocked(getWorldMapContent).mockResolvedValue({ zones: null, regions: [] } as never);
    await expect(loadEditorDataFromBackend(fallback, { fallbackToInitialZones: false })).rejects.toThrow('некорректные');
    vi.mocked(getWorldMapContent).mockRejectedValue(new Error('offline'));
    await expect(loadEditorDataFromBackend(fallback, { fallbackToInitialZones: false })).rejects.toThrow('offline');
  });

  it('retains the old gameplay fallback when the caller explicitly uses the legacy path', async () => {
    vi.mocked(getWorldMapContent).mockResolvedValue({ zones: [], regions: [] });
    expect((await loadEditorDataFromBackend(fallback)).zones).toHaveLength(1);
  });
});
