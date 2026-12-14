using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// What a chibi wears now, as slot overrides of its look: pure data, so the window only draws it (Р17: sword and clothes change on the character).
/// The hero wears what the game has equipped (no weapon means empty hands); an NPC holds its definition's weapon; clothes come from the
/// character's shared variation instance, so copies look alike (Р19). Unknown modules are skipped, never guessed.
/// </summary>
public static class RigWear
{
    public static Dictionary<string, string?>? Overrides(ChibiRig rig, ProjectDocument project, CharacterDefinition character, bool player, string? equippedWeaponId = null, string? equippedArmorId = null)
    {
        string? Visual(string? itemId) => itemId is null ? null : project.Items.FirstOrDefault(i => i.Id == itemId)?.VisualModuleId;
        Dictionary<string, string?>? overrides = null;
        void Wear(string? module) { if (module is not null && rig.Modules.TryGetValue(module, out var known)) (overrides ??= [])[known.Slot] = module; }
        if (player)
        {
            if (equippedWeaponId is null) (overrides ??= [])["token_main"] = null;
            Wear(Visual(equippedWeaponId)); Wear(Visual(equippedArmorId));
        }
        else Wear(Visual(character.WeaponItemId));
        // The weapon and armour above win over the template's slots.
        if (Variations.LookOf(project, character) is { } variant)
            foreach (var module in variant.Modules.Values)
                if (rig.Modules.TryGetValue(module, out var known) && !(overrides?.ContainsKey(known.Slot) ?? false)) (overrides ??= [])[known.Slot] = module;
        return overrides;
    }
}
