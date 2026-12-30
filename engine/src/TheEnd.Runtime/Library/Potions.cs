using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// What is drunk out of a flask, and the pot of fire that is thrown. Only those whose work the game knows: the others of the recipe book (against cold,
/// fear, poison; oils for a blade) wait for what they are against.
/// </summary>
public static class Potions
{
    public const string HealSmall = "potion_heal_small", Heal = "potion_heal", HealGreat = "potion_heal_great", Stamina = "potion_stamina", Mana = "potion_mana", FireMix = "potion_fire_mix";
    /// <summary>What a draught gives back of stamina and of mana.</summary>
    public const double StaminaGives = 60, ManaGives = 50;
    public static readonly IReadOnlyList<ItemDefinition> All =
    [
        Make(HealSmall, "Малое лечебное зелье", 12, 250, "Подорожник на воде. Возвращает 30 здоровья сразу.") with { Heal = 30 },
        Make(Heal, "Лечебное зелье", 30, 300, "Календра на воде. Возвращает 70 здоровья сразу.") with { Heal = 70 },
        Make(HealGreat, "Великое лечебное зелье", 90, 400, "Свет лумеари в вине. Возвращает 160 здоровья сразу.") with { Heal = 160 },
        Make(Stamina, "Зелье выносливости", 18, 300, "Камнелист на воде. Возвращает 60 выносливости и отдышку."),
        Make(Mana, "Зелье маны", 25, 300, "Фиркалес на воде. Возвращает 50 маны."),
        Make(FireMix, "Огненная смесь", 35, 600, "Горшочек с жиром и огнесеменем. Положите в быстрый слот и бросьте туда, куда указывает мышь: вспыхнет и будет гореть. Своих ног огонь не различает.")
    ];
    public static bool Is(string id) => All.Any(p => p.Id == id);
    /// <summary>Its picture among the materials.</summary>
    public static string? FileOf(string id) => Is(id) && Path.Combine(AppContext.BaseDirectory, "asset-packs", "materials-page", id + ".png") is var file && File.Exists(file) ? file : null;
    private static ItemDefinition Make(string id, string name, long price, long grams, string about) => new() { Id = id, Name = name, Kind = "consumable", Price = price, MassGrams = grams, Description = about };
}
