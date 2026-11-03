import { describe, expect, it } from 'vitest';
import { compareEquipmentValues } from './equipmentComparison';

describe('shared legacy and preview equipment comparison', () => {
  it('includes lost bonuses and penalties as well as new bonuses, without mutating input', () => {
    const current = Object.freeze({ strength: 2, perception: -1, dexterity: 0 });
    const next = Object.freeze({ constitution: 3, strength: 1 });
    expect(compareEquipmentValues(current, next)).toEqual([
      { key: 'constitution', label: 'constitution', current: 0, next: 3, diff: 3 },
      { key: 'strength', label: 'strength', current: 2, next: 1, diff: -1 },
      { key: 'perception', label: 'perception', current: -1, next: 0, diff: 1 },
    ]);
  });
  it('compares weapon against an empty slot and supports existing stat labels', () => {
    expect(compareEquipmentValues(undefined, { damage: 20 }, () => 'Урон')[0]).toEqual({ key: 'damage', label: 'Урон', current: 0, next: 20, diff: 20 });
  });
});
