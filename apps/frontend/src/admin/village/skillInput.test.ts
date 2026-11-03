import { describe, expect, it } from 'vitest';
import { skillPointerInput } from './skillInput';

describe('per-skill pointer input', () => {
  it('shows aim during hold and fires once on release, never on an unrelated release', () => {
    expect(skillPointerInput('aimRelease', 'up', false)).toEqual({ held: false, fire: false });
    const pressed = skillPointerInput('aimRelease', 'down', false);
    expect(pressed).toEqual({ held: true, fire: false });
    const released = skillPointerInput('aimRelease', 'up', pressed.held);
    expect(released).toEqual({ held: false, fire: true });
    expect(skillPointerInput('aimRelease', 'up', released.held).fire).toBe(false);
  });
  it('can fire a click-triggered skill on press without firing again on release', () => {
    expect(skillPointerInput('click', 'down', false).fire).toBe(true);
    expect(skillPointerInput('click', 'up', false).fire).toBe(false);
  });
  it('cancelling a held aim prevents a later release from casting', () => {
    const cancelled = skillPointerInput('aimRelease', 'cancel', true);
    expect(skillPointerInput('aimRelease', 'up', cancelled.held).fire).toBe(false);
  });
});
