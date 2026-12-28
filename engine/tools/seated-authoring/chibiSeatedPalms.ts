import type { BonePart, Entity } from '@/domain/types';

export const SEATED_TOKEN_ACTIONS = ['sit', 'rest', 'council_talk', 'eat_at_hearth', 'tell_stories'];

/** Existing painted hand sprites, placed by the same exported bones the game uses. */
export function tokenSeatedPalms(entity: Entity, clipName?: string): BonePart[] {
  if (!SEATED_TOKEN_ACTIONS.includes(clipName ?? '')) return [];
  const torso = entity.slots.find(s => s.slotId === 'token_torso')?.itemId ?? '';
  const skin = Number(entity.templateId.split('_').at(-1));
  const palette = /clothes_[456]$/.test(torso) ? 'steel' : /clothes_1$/.test(torso) ? 'leather' : ['warm','light','dark','olive'][skin] ?? 'warm';
  return ['main', 'off'].map((side, i) => ({
    id: 'token_palm_' + side, boneId: 'token_palm_' + side,
    content: { kind: 'raster', assetId: 'token_atlas_seated_palm_' + palette },
    naturalWidth: 44, naturalHeight: 44, localX: .34375, localY: -2.0625,
    zOffset: -600 + i,
  }));
}
