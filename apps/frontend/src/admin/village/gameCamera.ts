// World-space coverage stays the same on small and large maps.
export const GAME_VIEW_HEIGHT = 14;
export function gameZoom(value: number) { return Math.max(1, Math.min(2, value)); }
export function gameViewSpan(zoom: number, aspect: number) {
  const depth = GAME_VIEW_HEIGHT / gameZoom(zoom);
  return { width: depth * aspect, depth };
}
