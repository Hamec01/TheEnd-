using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// What a chibi wears now, as slot overrides of its look: pure data, so the window only draws it (Р17: sword and clothes change on the character).
/// The hero wears what the game has equipped. Weapons are in the hands only in combat mode: at peace the hands are empty, while armour and
/// the helmet stay on. An NPC holds its definition's weapon; clothes come from the
/// character's shared variation instance, so copies look alike (Р19). Unknown modules are skipped, never guessed.
/// </summary>
public static class RigWear
{
    /// <summary>What the hero has on: right and left hand, body, head, and whether the weapons are drawn.</summary>
    public sealed record HeroWear(string? MainHand, string? OffHand, string? Body, string? Head, bool Armed);

    /// <summary>What covers the hands (a palette of the hands' pack), or null for bare hands. Gloves put on win over those that come with the armour.</summary>
    public static string? Glove(ProjectDocument project, string? armorId, string? glovesId = null)
    {
        string? Look(string? id) => id is null ? null : project.Items.FirstOrDefault(i => i.Id == id)?.HandsLook;
        return Look(glovesId) ?? Look(armorId);
    }

    public static Dictionary<string, string?>? Overrides(ChibiRig rig, ProjectDocument project, CharacterDefinition character, bool player, HeroWear? hero = null)
    {
        string? Visual(string? itemId) => itemId is null ? null : project.Items.FirstOrDefault(i => i.Id == itemId)?.VisualModuleId;
        Dictionary<string, string?>? overrides = null;
        void Wear(string? module) { if (module is not null && rig.Modules.TryGetValue(module, out var known)) (overrides ??= [])[known.Slot] = module; }
        if (player)
        {
            var armed = hero?.Armed == true;
            // Empty hands unless the weapons are drawn: the look's own weapon is never shown on the hero.
            (overrides ??= [])["token_main"] = null; overrides["token_off"] = null; overrides["token_support"] = null;
            if (armed) { Wear(Visual(hero!.MainHand)); Wear(Visual(hero.OffHand)); }
            Wear(Visual(hero?.Body)); Wear(Visual(hero?.Head));
        }
        else { Wear(Visual(character.WeaponItemId)); foreach (var worn in character.WornItemIds) Wear(Visual(worn)); }
        // The weapon and armour above win over the template's slots.
        if (Variations.LookOf(project, character) is { } variant)
            foreach (var module in variant.Modules.Values)
                if (rig.Modules.TryGetValue(module, out var known) && !(overrides?.ContainsKey(known.Slot) ?? false)) (overrides ??= [])[known.Slot] = module;
        if (character.Girth is { } girth) (overrides ??= [])[ChibiRig.Girth] = girth.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (character.Stature is { } stature) (overrides ??= [])[ChibiRig.Stature] = stature.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return overrides;
    }
}
