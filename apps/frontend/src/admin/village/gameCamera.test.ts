import { describe, expect, it } from 'vitest';
import { gameViewSpan, gameZoom } from './gameCamera';

describe('game camera coverage', () => {
  it('cannot reveal more world than the base view after repeated zoom-out', () => {
    let zoom = 2;
    for (let i = 0; i < 100; i++) zoom = gameZoom(zoom / 1.25);
    expect(zoom).toBe(1);
    expect(gameViewSpan(zoom, 16 / 9).depth).toBe(14);
  });
  it('allows a closer view and keeps coverage consistent across viewport shapes', () => {
    expect(gameViewSpan(gameZoom(100), 2)).toEqual({ width: 14, depth: 7 });
    expect(gameViewSpan(1, 1)).toEqual({ width: 14, depth: 14 });
    expect(gameViewSpan(1, 2)).toEqual({ width: 28, depth: 14 });
  });
});
