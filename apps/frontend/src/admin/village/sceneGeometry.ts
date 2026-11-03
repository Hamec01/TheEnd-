import { distance, type Placement, type Point } from './villageApi';

export type TransformMode = 'move' | 'rotate' | 'scale';
export const clamp = (value: number, min: number, max: number) => Math.max(min, Math.min(max, value));
export const rounded = (value: number) => Math.round(value * 100) / 100;
export function scenePoint(point: Point, width: number, depth: number, snap: boolean, step: number): Point {
  const quantize = (v: number) => rounded(snap ? Math.round(v / step) * step : v);
  return { x: clamp(quantize(point.x), .4, width - .41), z: clamp(quantize(point.z), .4, depth - .41) };
}
export function transformed(original: Placement, start: Point, current: Point, mode: TransformMode, width: number, depth: number, snap = false, step = 1): Placement {
  if (mode === 'move') return { ...original, position: scenePoint({ x: original.position.x + current.x - start.x, z: original.position.z + current.z - start.z }, width, depth, snap, step) };
  if (mode === 'scale') return { ...original, scale: rounded(clamp((original.scale ?? 1) * distance(original.position, current) / Math.max(.1, distance(original.position, start)), .25, 4)) };
  const angle = Math.atan2(current.z - original.position.z, current.x - original.position.x) - Math.atan2(start.z - original.position.z, start.x - original.position.x);
  const degrees = (original.rotation ?? 0) + angle * 180 / Math.PI;
  let rotation = (degrees % 360 + 540) % 360 - 180;
  if (snap) rotation = Math.round(rotation / 15) * 15;
  return { ...original, rotation: rounded(rotation) };
}
export function objectBounds(kind: string) {
  switch (kind) {
    case 'tree': return { width: 4.4, height: 6.2 };
    case 'house': return { width: 8, height: 6.4 };
    case 'forge': return { width: 7.2, height: 6 };
    case 'mine': return { width: 4.6, height: 4 };
    case 'well': return { width: 2.4, height: 2.8 };
    case 'arena': return { width: 12, height: 12 };
    default: return { width: 1.9, height: 2 };
  }
}
export function collisionRadius(o: Placement) {
  return o.collisionRadius ?? (['house', 'forge'].includes(o.kind) ? 1.3 : ['tree', 'well', 'mine'].includes(o.kind) ? .7 : 0);
}
