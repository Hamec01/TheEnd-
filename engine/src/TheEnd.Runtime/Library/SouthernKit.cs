using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

namespace TheEnd.Runtime.Library;

/// <summary>
/// Tel'faren and Artalon: weapons, armour, clothes and headgear as things of the game, and the people who wear them. The pictures are modules and
/// looks of the chibi pack; here is what they weigh, cost and do. Nothing enters a project by itself: the author adds it with a button.
/// </summary>
public static class SouthernKit
{
    public const string Pack = "telfaren-buildings-v1";
    private static ItemPart Of(string part, string material, long many = 1) => new() { Part = part, MaterialId = ItemCatalogue.MaterialPrefix + material, Quantity = many };

    /// <summary>A cut and a thrust from the few numbers a weapon is told by, in the proportions of the weapons the game already has:
    /// a short raise, so that the click is answered, and a long way back. A sword strikes once a second, an axe a little slower, a great sword in a second and a half.</summary>
    private static List<AttackDefinition> Blows(AttackProfile a, bool twoHanded, bool thrustFirst)
    {
        double wide = twoHanded ? 75 : 60, cut = thrustFirst ? Math.Round(a.Damage * .7) : a.Damage, stab = thrustFirst ? a.Damage : Math.Round(a.Damage * 1.15);
        var slash = new AttackDefinition { Id = "slash", Name = "Рубящий", Type = "slash", Damage = cut, WindupMs = Math.Round(a.WindupMs * .8), ActiveMs = Math.Round(a.ActiveMs * .8 + 40), RecoveryMs = Math.Round(a.RecoveryMs * 1.85), Reach = Math.Round(a.Range + .3, 2), TraceRadius = .08, ArcFrom = -wide, ArcTo = wide, MaxTargets = 3 };
        var thrust = new AttackDefinition { Id = "thrust", Name = "Колющий", Type = "thrust", Damage = stab, WindupMs = Math.Round(a.WindupMs * .72), ActiveMs = Math.Round(a.ActiveMs * .8), RecoveryMs = Math.Round(a.RecoveryMs * 1.9), Reach = Math.Round(a.Range * (thrustFirst ? 1 : 1.12), 2), ReachFrom = Math.Round(a.Range * .4, 2), TraceRadius = .06, MaxTargets = 1 };
        return thrustFirst ? [thrust, slash] : [slash, thrust];
    }
    private static ItemDefinition Weapon(int picture, string id, string name, string about, long price, double damage, double range, double windup, double recovery, ItemPart[] parts, bool twoHanded = false, bool thrustFirst = false, string? stat = null)
    {
        var attack = new AttackProfile { Damage = Math.Round(damage * 1.6), Range = range, ArcDegrees = thrustFirst ? 40 : 100, WindupMs = windup, ActiveMs = 120, RecoveryMs = recovery };
        return new() { Id = "w_" + id, Name = name, Description = about, Kind = "weapon", Price = price, Attack = attack, Attacks = Blows(attack, twoHanded, thrustFirst), Slot = "mainHand", TwoHanded = twoHanded ? true : null, DamageStat = stat, VisualModuleId = "artalon_weapons_" + picture, Composition = new() { Parts = [.. parts] } };
    }
    private static ItemDefinition Worn(string atlas, int picture, string id, string name, string about, long price, double armor, string? weight, params ItemPart[] parts) =>
        new() { Id = id, Name = name, Description = about, Kind = "armor", Price = price, Armor = armor, Weight = weight, Slot = atlas.EndsWith("headgear", StringComparison.Ordinal) ? "head" : "body", VisualModuleId = atlas + "_" + picture, Composition = new() { Parts = [.. parts] } };

    public static readonly IReadOnlyList<ItemDefinition> Weapons =
    [
        Weapon(0, "telfaren_sabre", "Сабля Тел'фарена", "Лёгкий изогнутый клинок южных всадников.", 95, 12, 1.6, 200, 280, [Of("клинок", "ingot_steel", 2), Of("гарда", "bronze_fitting"), Of("рукоять", "billet_walnut"), Of("обмотка", "straps")]),
        Weapon(1, "rok_gor", "Меч «Рок Гор»", "Широкий двуручный меч мастеров Арталона.", 240, 24, 1.9, 430, 520, [Of("клинок", "ingot_steel", 5), Of("гарда и навершие", "gold_fitting", 2), Of("рукоять", "billet_oak", 2), Of("обмотка", "straps", 2), Of("краска обмотки", "lorinara")], twoHanded: true),
        Weapon(2, "southern_spear", "Копьё Южных Ветров", "Длинное копьё с бронзовым листом и красной лентой.", 110, 15, 2.4, 280, 380, [Of("наконечник", "ingot_bronze"), Of("кольца", "bronze_fitting"), Of("древко", "billet_ash", 5), Of("лента", "cloth"), Of("краска ленты", "lorinara")], twoHanded: true, thrustFirst: true),
        Weapon(3, "drakken_pick", "Клевец Драккенхольма", "Гномья работа: с одной стороны молот, с другой клюв.", 120, 17, 1.4, 340, 430, [Of("голова", "ingot_steel", 3), Of("клюв", "ingot_bronze"), Of("рукоять", "billet_ash", 2), Of("обмотка", "straps")]),
        Weapon(4, "yatagan", "Ятаган Ликериана", "Тяжёлый кривой клинок следопытов.", 105, 13, 1.6, 240, 320, [Of("клинок", "ingot_steel", 3), Of("гарда", "bronze_fitting"), Of("рукоять", "billet_walnut"), Of("обмотка", "straps")]),
        Weapon(5, "four_winds_staff", "Посох Четырёх Ветров", "Резной посох с синим кристаллом. Бьёт тем сильнее, чем умнее хозяин.", 190, 13, 1.9, 300, 380, [Of("древко", "billet_walnut", 6), Of("оправа", "gold_fitting"), Of("кристалл", "blue_glass", 6)], twoHanded: true, stat: HeroRules.Intelligence),
        Weapon(6, "jambiya", "Джамбия кочевника", "Кривой кинжал. Короткий, зато быстрый.", 65, 8, 1.1, 130, 200, [Of("клинок", "ingot_steel"), Of("оправа", "gold_fitting"), Of("рукоять", "billet_walnut")]),
        Weapon(7, "harrow_cutlass", "Абордажная сабля Харроуделла", "Короткая морская сабля с закрытой гардой.", 90, 12, 1.5, 210, 290, [Of("клинок", "ingot_steel", 2), Of("гарда", "bronze_fitting", 2), Of("рукоять", "billet_walnut"), Of("обмотка", "straps")]),
    ];
    public static readonly IReadOnlyList<ItemDefinition> Armour =
    [
        Worn("artalon_armor", 0, "b_guildenfort_guard", "Броня стража Гильденфорта", "Стальная кираса с красным шарфом.", 220, 15, "heavy", Of("кираса", "ingot_steel", 9), Of("подкладка", "cloth", 2), Of("шарф", "cloth"), Of("краска", "lorinara", 2), Of("ремни", "straps", 3)),
        Worn("artalon_armor", 1, "b_southern_lamellar", "Ламелляр Южных Ветров", "Бронзовые чешуйки на плотной ткани.", 170, 12, "medium", Of("чешуя", "ingot_bronze", 7), Of("основа", "cloth", 3), Of("ремни", "straps", 4)),
        Worn("artalon_armor", 2, "b_drakken_cuirass", "Кираса кузниц Драккенхольма", "Тёмное железо с медными накладками.", 230, 16, "heavy", Of("кираса", "ingot_iron", 11), Of("накладки", "ingot_copper", 2), Of("подкладка", "leather", 2), Of("ремни", "straps", 3)),
        Worn("artalon_armor", 3, "b_telfaren_mail", "Кольчуга воина Тел'фарена", "Кольчуга под песочной накидкой.", 165, 12, "medium", Of("кольчуга", "rings", 80), Of("наплечники", "ingot_steel", 2), Of("накидка", "cloth", 2), Of("пояс", "straps", 2)),
        Worn("artalon_armor", 4, "b_iron_heart", "Латы Железного Сердца", "Парадные латы с золотой отделкой.", 320, 18, "heavy", Of("латы", "ingot_steel", 11), Of("отделка", "gold_fitting", 4), Of("подкладка", "cloth", 2), Of("краска", "lorinara", 2), Of("ремни", "straps", 4)),
        Worn("artalon_armor", 5, "b_likerian_brigandine", "Бригантина наёмника Ликериана", "Толстая кожа на заклёпках.", 110, 9, "medium", Of("основа", "leather", 5), Of("пластины", "ingot_iron", 3), Of("заклёпки", "rivets", 30), Of("ремни", "straps", 3)),
        Worn("artalon_armor", 6, "b_harrow_cuirass", "Морская кираса Харроуделла", "Стальной нагрудник поверх синего плаща.", 200, 14, "heavy", Of("кираса", "ingot_steel", 7), Of("плащ", "cloth", 3), Of("краска", "woad", 3), Of("ремни", "straps", 3)),
        Worn("artalon_armor", 7, "b_dragon_fang", "Чешуя Храма Драконьего Клыка", "Красно-золотая чешуя храмовых воинов.", 300, 16, "medium", Of("чешуя", "ingot_bronze", 8), Of("золочение", "gold_fitting", 3), Of("основа", "leather", 3), Of("краска", "lorinara", 4), Of("пояс", "straps", 3)),
    ];
    public static readonly IReadOnlyList<ItemDefinition> Clothes =
    [
        Worn("telfaren_clothes", 0, "b_nomad_robe", "Одеяние кочевника Тел'фарена", "Лёгкая ткань от солнца и бирюзовый шарф.", 35, 2, "light", Of("одеяние", "cloth", 4), Of("краска", "woad", 2), Of("пояс", "straps")),
        Worn("telfaren_clothes", 1, "b_caravan_tunic", "Туника караванщика Оазиса", "Рубаха, жилет и ремни для поклажи.", 40, 3, "light", Of("рубаха", "cloth", 3), Of("жилет", "leather"), Of("ремни", "straps", 3)),
        Worn("telfaren_clothes", 2, "b_merchant_kaftan", "Кафтан купца Харроуделла", "Расшитый кафтан богатого человека.", 90, 2, "light", Of("кафтан", "cloth", 5), Of("вышивка", "gold_fitting"), Of("краска", "woad", 3)),
        Worn("telfaren_clothes", 3, "b_tracker_cloak", "Плащ следопыта Ликериана", "Плотный плащ цвета песка.", 45, 3, "light", Of("плащ", "cloth", 4), Of("подбой", "wool", 2), Of("пояс", "straps", 2)),
        Worn("telfaren_clothes", 4, "b_four_winds_robe", "Мантия мага Четырёх Ветров", "Мантия с золотым узором ветра.", 120, 2, "light", Of("мантия", "cloth", 6), Of("застёжка и узор", "gold_fitting", 2), Of("краска", "woad", 2)),
        Worn("telfaren_clothes", 5, "b_guilden_apron", "Туника ремесленника Гильденфорта", "Кожаный фартук, которому не страшны искры.", 45, 4, "light", Of("рубаха", "cloth", 2), Of("фартук", "leather", 2), Of("ремни", "straps", 2)),
        Worn("telfaren_clothes", 6, "b_arintal_jacket", "Куртка моряка Арин'Тала", "Синяя куртка и полосатая рубаха.", 40, 2, "light", Of("куртка", "cloth", 4), Of("краска", "woad", 3)),
        Worn("telfaren_clothes", 7, "b_artalon_doublet", "Камзол знати Арталона", "Красный камзол с золотыми застёжками.", 110, 3, "light", Of("камзол", "cloth", 4), Of("наплечники", "leather"), Of("застёжки", "gold_fitting", 2), Of("краска", "lorinara", 4)),
    ];
    public static readonly IReadOnlyList<ItemDefinition> Headgear =
    [
        Worn("telfaren_headgear", 0, "h_turban", "Тюрбан Тел'фарена", "Спасает от солнца. Спереди брошь.", 30, 1, null, Of("ткань", "cloth", 2), Of("брошь", "gold_fitting"), Of("камень", "blue_glass"), Of("краска", "woad")),
        Worn("telfaren_headgear", 1, "h_keffiyeh", "Куфия кочевника Ликериана", "Клетчатый платок с чёрным жгутом.", 18, 1, null, Of("платок", "cloth", 2), Of("жгут", "wool")),
        Worn("telfaren_headgear", 2, "h_guilden_shishak", "Шишак стража Гильденфорта", "Стальной шлем с наносником и шипом.", 95, 5, null, Of("купол", "ingot_steel", 3), Of("заклёпки", "rivets", 8), Of("подшлемник", "cloth"), Of("ремешок", "straps")),
        Worn("telfaren_headgear", 3, "h_wind_helm", "Бронзовый шлем Южных Ветров", "Бронзовый шлем с тканью от солнца.", 85, 4, null, Of("купол", "ingot_bronze", 3), Of("бармица", "cloth"), Of("ремешок", "straps")),
        Worn("telfaren_headgear", 4, "h_drakken_helm", "Гномий шлем Драккенхольма", "Тяжёлый шлем с медным гребнем.", 110, 6, null, Of("купол", "ingot_iron", 4), Of("гребень", "ingot_copper"), Of("подшлемник", "leather"), Of("ремешок", "straps")),
        Worn("telfaren_headgear", 5, "h_oasis_hood", "Капюшон Оазиса Жизни", "Мягкий капюшон с расшитым краем.", 28, 1, null, Of("капюшон", "cloth", 2), Of("застёжки", "bronze_fitting")),
        Worn("telfaren_headgear", 6, "h_captain_hat", "Шляпа капитана Харроуделла", "Её видели во всех портах.", 60, 1, null, Of("шляпа", "leather", 2), Of("кант", "bronze_fitting"), Of("краска", "woad", 2)),
        Worn("telfaren_headgear", 7, "h_four_winds_crown", "Венец мага Четырёх Ветров", "Крылатый венец с синим камнем.", 180, 3, null, Of("венец", "ingot_bronze", 2), Of("отделка", "gold_fitting", 2), Of("камень", "blue_glass", 2)),
    ];
    public static IEnumerable<ItemDefinition> Things => Weapons.Concat(Armour).Concat(Clothes).Concat(Headgear);

    /// <summary>Who settles a southern village; the looks are ids of the chibi pack.</summary>
    public static readonly (string Name, string Look, bool Woman, long Many)[] Villagers =
    [
        ("Кочевник Тел'фарена", "look:telfaren_nomad", false, 1), ("Караванщик Оазиса", "look:telfaren_caravaner", false, 1), ("Купец Харроуделла", "look:telfaren_merchant", false, 1), ("Следопыт Ликериана", "look:telfaren_tracker", false, 1), ("Ремесленник Гильденфорта", "look:telfaren_craftsman", false, 1),
        ("Жительница Тел'фарена", "look:telfaren_woman", true, 1), ("Дева Оазиса", "look:telfaren_oasis_woman", true, 1), ("Чародейка Четырёх Ветров", "look:telfaren_mage", true, 1), ("Мореходка Арин'Тала", "look:telfaren_sailor", true, 1), ("Дама Арталона", "look:artalon_noble", true, 1),
    ];
    public static CharacterDefinition Villager(ProjectDocument p, (string Name, string Look, bool Woman, long Many) who) => ContentAuthoring.Villager(p, (who.Name, who.Look, who.Woman));

    /// <summary>Two guards and an armourer who sells all of it; they are put on the map from the list of characters.</summary>
    public static IReadOnlyList<CharacterDefinition> Soldiers()
    {
        CharacterDefinition Guard(string id, string name, string look, string weapon, AttackProfile attack) => new()
        {
            Id = id, Name = name, Role = "neutral", SocialRole = "guard", MotionSet = look, MaxHp = 160, Armor = 4, MoveSpeed = 3.2, AggroRadius = 0, Attack = attack, WeaponItemId = weapon, RewardGold = 0, RewardXp = 0, RespawnSeconds = 300, Level = 4,
            Stats = new() { Strength = 8, Constitution = 8, Dexterity = 6, Intelligence = 5, Willpower = 7, Perception = 8, Luck = 5 },
            Personality = new() { Courage = 85, Greed = 20, Honesty = 75, Sociability = 50, Industriousness = 60, Curiosity = 40, Loyalty = 85, Suspicion = 55 }
        };
        return
        [
            Guard("guard_artalon", "Воин Арталона", "look:artalon_warrior", "w_telfaren_sabre", new() { Damage = 12, Range = 1.6, ArcDegrees = 100, WindupMs = 450, ActiveMs = 150, RecoveryMs = 450 }),
            Guard("guard_southern_wind", "Страж Южных Ветров", "look:artalon_wind_guard", "w_southern_spear", new() { Damage = 13, Range = 2.4, ArcDegrees = 40, WindupMs = 480, ActiveMs = 150, RecoveryMs = 480 }),
            new() { Id = "armorer_south", Name = "Оружейник юга", Role = "neutral", MotionSet = "look:telfaren_craftsman", MaxHp = 100, Armor = 0, MoveSpeed = 2, AggroRadius = 0, RewardGold = 0, RewardXp = 0, RespawnSeconds = 90,
                Attack = new() { Damage = 5, Range = 1.3, ArcDegrees = 90, WindupMs = 250, ActiveMs = 120, RecoveryMs = 350 }, ShopItemIds = [.. Things.Select(t => t.Id)] },
        ];
    }

    /// <summary>What the project does not have yet: things, the materials they are made of, and the soldiers. What the author has changed stays.</summary>
    public static (List<ItemDefinition> Items, List<CharacterDefinition> People) Missing(ProjectDocument project)
    {
        var known = project.Items.Select(i => i.Id).ToHashSet(StringComparer.Ordinal); var things = Things.Where(t => !known.Contains(t.Id)).ToList();
        var needed = things.SelectMany(t => t.Composition!.Parts).Select(p => p.MaterialId).ToHashSet(StringComparer.Ordinal);
        return ([.. ItemCatalogue.Materials.Where(m => needed.Contains(m.Id) && !known.Contains(m.Id)), .. things], [.. Soldiers().Where(s => project.Characters.All(c => c.Id != s.Id))]);
    }
}
