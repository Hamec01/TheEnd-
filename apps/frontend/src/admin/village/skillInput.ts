export type SkillInputMode = 'aimRelease' | 'click';
/** A release without a preceding press never fires an aimed skill. */
export function skillPointerInput(mode: SkillInputMode, phase: 'down' | 'up' | 'cancel', held: boolean) {
  if (phase === 'cancel') return { held: false, fire: false };
  if (mode === 'click') return { held: false, fire: phase === 'down' };
  return { held: phase === 'down', fire: phase === 'up' && held };
}
