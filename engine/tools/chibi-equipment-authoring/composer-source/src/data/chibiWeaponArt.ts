/** Landmarks in the ORIGINAL atlas crop, before canonical/profile mirroring.
 * The primary cutting edge is explicit: an ornamental raven beak, a hammer
 * poll, or a rear spike must never be mistaken for the main blade.
 */
export interface TokenWeaponArt {
  kind: "axe" | "blade" | "bow" | "balanced" | "point";
  grip: readonly [number, number];
  edge?: readonly [number, number];
  string?: readonly [number, number];
  nock?: readonly [number, number];
}
export const TOKEN_WEAPON_ART: Record<string, TokenWeaponArt> = {
  materials_crossbow: { kind:"point", grip:[50/132,49/65], nock:[62.075/132,24.375/65] },
  materials_long_bow: { kind:"bow", grip:[.93,.5], string:[.025,.5],nock:[.025,.5] },
  materials_sickle: { kind:"blade", grip:[.4,.82], edge:[.9,.08] },
  materials_dagger: { kind:"point", grip:[.5,.81] },
  materials_staff: { kind:"point", grip:[.5,.80] },
  materials_wand: { kind:"point", grip:[.5,.80] },
  arsenal_halberd_0: { kind:"axe", grip:[.4003,.78], edge:[.9,.22] },
  arsenal_morningstar_0: { kind:"balanced", grip:[.5,.82] },
  arsenal_zweihander_0: { kind:"balanced", grip:[.5,.85] },
  arsenal_estoc_0: { kind:"point", grip:[.5,.85] },
  arsenal_yatagan_0: { kind:"blade", grip:[.338,.85], edge:[.8,.3] },
  arsenal_flamberge_0: { kind:"balanced", grip:[.5,.85] },
  weapons_0: { kind:"bow", grip:[.15,.5], string:[.94,.5],nock:[.94,.5] },
  weapons_1: { kind:"point", grip:[.5,.8] },
  weapons_2: { kind:"balanced", grip:[.5,.82] },
  weapons_3: { kind:"balanced", grip:[.5,.85] },
  weapons_4: { kind:"axe", grip:[.23,.78], edge:[.9,.19] },
  weapons_5: { kind:"balanced", grip:[.5,.8] },
  weapons_6: { kind:"balanced", grip:[.5,.5] },
  weapons_7: { kind:"point", grip:[.5,.8] },
  swords_fantasy_0: { kind:"balanced", grip:[.5,.84] },
  swords_fantasy_1: { kind:"balanced", grip:[.5,.84] },
  swords_fantasy_2: { kind:"balanced", grip:[.5,.84] },
  swords_fantasy_3: { kind:"blade", grip:[.35,.85], edge:[.76,.3] },
  swords_fantasy_4: { kind:"balanced", grip:[.5,.86] },
  swords_fantasy_5: { kind:"blade", grip:[.3,.83], edge:[.8,.3] },
  swords_fantasy_6: { kind:"blade", grip:[.35,.85], edge:[.65,.3] },
  swords_fantasy_7: { kind:"balanced", grip:[.5,.84] },
  axes_fantasy_0: { kind:"axe", grip:[.1749,.78], edge:[.86,.25] },
  axes_fantasy_1: { kind:"axe", grip:[.2937,.78], edge:[.86,.3] },
  axes_fantasy_2: { kind:"axe", grip:[.5195,.78], edge:[.12,.3] },
  axes_fantasy_3: { kind:"axe", grip:[.5,.78], edge:[.86,.3] },
  axes_fantasy_4: { kind:"axe", grip:[.4219,.78], edge:[.86,.33] },
  axes_fantasy_5: { kind:"axe", grip:[.2353,.78], edge:[.86,.31] },
  axes_fantasy_6: { kind:"axe", grip:[.1653,.78], edge:[.86,.31] },
  axes_fantasy_7: { kind:"axe", grip:[.5016,.78], edge:[.86,.3] },
  axes_more_fantasy_0: { kind:"axe", grip:[.2139,.78], edge:[.86,.26] },
  axes_more_fantasy_1: { kind:"axe", grip:[.5142,.78], edge:[.86,.34] },
  axes_more_fantasy_2: { kind:"axe", grip:[.4582,.78], edge:[.86,.3] },
  axes_more_fantasy_3: { kind:"axe", grip:[.4982,.78], edge:[.86,.27] },
  axes_more_fantasy_4: { kind:"axe", grip:[.3857,.78], edge:[.86,.35] },
  axes_more_fantasy_5: { kind:"axe", grip:[.4583,.78], edge:[.86,.28] },
  axes_more_fantasy_6: { kind:"axe", grip:[.3594,.78], edge:[.86,.3] },
  axes_more_fantasy_7: { kind:"axe", grip:[.4965,.78], edge:[.86,.3] },
  work_tools_2: { kind:"blade", grip:[.25,.8], edge:[.82,.3] },
  work_tools_14: { kind:"blade", grip:[.4,.8], edge:[.8,.2] },
};

export function tokenWeaponArtMirrored(id: string): boolean {
  const art = TOKEN_WEAPON_ART[id];
  return !!art && (art.kind === "bow" ? art.string![0] > art.grip[0] : !!art.edge && art.edge[0] < art.grip[0]);
}
export function tokenWeaponArtPoint(id: string, point: readonly [number, number]): [number, number] {
  return [tokenWeaponArtMirrored(id) ? 1-point[0] : point[0], point[1]];
}

export const TOKEN_BOW_METRICS = { width:39, height:130, y:-28, arrowWidth:12, arrowHeight:80, nock:[.5,.98] as const, tip:[.5,.04] as const };
/** Match the actual mirrored string, not the center of the atlas rectangle. */
export function tokenNockedArrowPose(bow: { tx:number; ty:number; scaleX:number }) {
  const [x,y] = tokenWeaponArtPoint("weapons_0",TOKEN_WEAPON_ART.weapons_0.string!);
  return { rotation:90, scaleX:1, scaleY:1,
    tx:bow.tx+(x-.5)*TOKEN_BOW_METRICS.width*bow.scaleX+(TOKEN_BOW_METRICS.nock[1]-.5)*TOKEN_BOW_METRICS.arrowHeight,
    ty:bow.ty+TOKEN_BOW_METRICS.y+(y-.5)*TOKEN_BOW_METRICS.height };
}
