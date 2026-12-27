import type { Entity, SlotAssignment } from "@/domain/types";
import { tokenModuleAllowed } from "./chibiGender";
import { tokenAgeAllowsBeard } from "./chibiAge";

const twoHanded = new Set(["token_item_materials_crossbow", "token_item_materials_long_bow","token_item_weapons_0", "token_item_weapons_1", "token_item_weapons_3", "token_item_props_3", "token_item_swords_fantasy_2", "token_item_swords_fantasy_6", ...[0, 1, 6, 8, 16, 17, 19, 23].map(i => `token_item_work_tools_${i}`)]);
for (const id of ["arsenal_halberd_0", "arsenal_zweihander_0", "arsenal_flamberge_0", "axes_fantasy_3", "axes_fantasy_5", "axes_fantasy_7", "axes_more_fantasy_0", "axes_more_fantasy_1", "axes_more_fantasy_4", "axes_more_fantasy_7"]) twoHanded.add(`token_item_${id}`);
export function isTokenTwoHanded(id?: string | null) { return !!id && twoHanded.has(id); }

/** The last explicit equipment choice wins. A clip never chooses equipment. */
export function enforceTokenEquipment(slots: SlotAssignment[], changedSlot: string): SlotAssignment[] {
  const main = slots.find(s => s.slotId === "token_main");
  const off = slots.find(s => s.slotId === "token_off");
  if (!isTokenTwoHanded(main?.itemId) || !off?.itemId) return slots;
  return slots.map(s => s.slotId === (changedSlot === "token_off" ? "token_main" : "token_off") ? { ...s, itemId: null } : s);
}

/** Preserve hidden selections so removing a hat restores the hairstyle. */
export function tokenSlotVisible(entity: Entity, slot: string): boolean {
  if (!entity.templateId.startsWith("chibi_token_skin_")) return true;
  const equipped = (id: string) => entity.slots.find(s => s.slotId === id)?.itemId;
  if(slot==='token_mouth'&&entity.appearance?.tokenFace?.showMouth===false)return false;
  const hat = equipped("token_headgear");
  if (slot === "token_beard" && !tokenAgeAllowsBeard(entity.appearance?.tokenAge)) return false;
  if (!tokenModuleAllowed(slot, equipped(slot)?.replace("token_item_", "") ?? "", entity.appearance?.sex ?? "male")) return false;
  if (slot === "token_hair" && hat) return false;
  if (slot === "token_brows" && ["token_item_face_5", "token_item_face_7", "token_item_face_plus_12"].includes(equipped("token_eyes") ?? "")) return false;
  if (slot === "token_off" && isTokenTwoHanded(equipped("token_main"))) return false;
  if (slot === "token_projectile" && equipped("token_main") !== "token_item_weapons_0") return false;
  if(slot === "token_projectile" && equipped("token_main")==="token_item_weapons_0" && /__(bow_attack|bow_aim_shoot|full_draw_shot)$/.test(entity.activeAnimationClipId??"")) return false;
  if (["token_item_helmets_1", "token_item_helmets_5"].includes(hat ?? "")) {
    return !["token_eyes", "token_nose", "token_mouth", "token_scar", "token_freckles", "token_mole", "token_brows", "token_beard", "token_patch", "token_circlet", "token_headshape"].includes(slot);
  }
  return true;
}
