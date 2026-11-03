import { describe, expect, it } from 'vitest';
import { objectBounds, scenePoint, transformed } from './sceneGeometry';
import type { Placement, Point } from './villageApi';

const house: Placement = { id: 'house', kind: 'house', name: 'Дом', position: { x: 8, z: 7 }, scale: 1, rotation: 0 };
describe('free scene transforms', () => {
  it('preserves fractional coordinates without snapping', () => {
    expect(scenePoint({ x: 12.37, z: 8.19 }, 40, 28, false, 1)).toEqual({ x: 12.37, z: 8.19 });
    expect(scenePoint({ x: 12.37, z: 8.19 }, 40, 28, true, .5)).toEqual({ x: 12.5, z: 8 });
  });
  it('keeps the grab offset instead of jumping the pivot to the cursor', () => {
    expect(transformed(house, { x: 10, z: 5 }, { x: 10.37, z: 6.19 }, 'move', 40, 28).position).toEqual({ x: 8.37, z: 8.19 });
    expect(house.position).toEqual({ x: 8, z: 7 });
  });
  it('snaps only when explicitly requested and clamps to world bounds', () => {
    expect(transformed(house, { x: 10, z: 5 }, { x: 10.37, z: 6.19 }, 'move', 40, 28, true, .5).position).toEqual({ x: 8.5, z: 8 });
    expect(scenePoint({ x: -8, z: 900 }, 40, 28, false, 1)).toEqual({ x: .4, z: 27.59 });
  });
  it('scales about the object pivot without modifying its collision', () => {
    const scaled = transformed({ ...house, collisionRadius: 2.1 }, { x: 10, z: 7 }, { x: 12, z: 7 }, 'scale', 40, 28);
    expect(scaled.scale).toBe(2); expect(scaled.position).toEqual(house.position); expect(scaled.collisionRadius).toBe(2.1);
  });
  it('rotates through the angle wrap and supports optional 15 degree snapping', () => {
    const p = (angle: number): Point => ({ x: 8 + Math.cos(angle * Math.PI / 180) * 3, z: 7 + Math.sin(angle * Math.PI / 180) * 3 });
    expect(transformed({ ...house, rotation: -360 }, p(170), p(-170), 'rotate', 40, 28).rotation).toBe(20);
    expect(transformed(house, p(0), p(23), 'rotate', 40, 28, true).rotation).toBe(30);
  });
  it('keeps buildings and trees larger than a character', () => {
    expect(objectBounds('house').width).toBeGreaterThan(objectBounds('elder').width * 3);
    expect(objectBounds('tree').height).toBeGreaterThan(objectBounds('elder').height * 2);
  });
});
