using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The hero's levels, points and what they do. Every number of the rules is here (docs/CHARACTER_STATS.ru.md), and the fight, the player's
/// windows and the checks all ask here, so what the screen promises is what the blow does.
/// </summary>
public static class HeroRules
{
    public const long MaxLevel = 99, StartPoints = 10, PointsPerLevel = 3, StartStat = 5, MaxStat = 100;
    public const double HpPerLevel = 10, HpPerConstitution = 8, HpPerPoint = 5, ManaBase = 50, ManaPerPoint = 4, StaminaBase = 100, StaminaPerPoint = 4;
    /// <summary>Constitution up to this does not slow the hero.</summary>
    public const long FreeConstitution = 20;

    public const string Strength = "strength", Constitution = "constitution", Dexterity = "dexterity", Intelligence = "intelligence", Willpower = "willpower",
        Perception = "perception", Luck = "luck", Hp = "hp", Mana = "mana", Stamina = "stamina";
    public static readonly IReadOnlyList<string> Stats = [Strength, Constitution, Dexterity, Intelligence, Willpower, Perception, Luck];
    /// <summary>Points may also go straight into these, without a ceiling.</summary>
    public static readonly IReadOnlyList<string> Resources = [Hp, Mana, Stamina];
    public static readonly IReadOnlyList<string> All = [.. Stats, .. Resources];
    public static readonly StatPoints None = new();

    public static string Name(string stat) => stat switch
    {
        Strength => "Сила", Constitution => "Телосложение", Dexterity => "Ловкость", Intelligence => "Интеллект", Willpower => "Воля", Perception => "Восприятие", Luck => "Удача",
        Hp => "Здоровье", Mana => "Мана", Stamina => "Стамина", _ => stat
    };
    public static long Get(StatPoints? points, string stat) => points is null ? 0 : stat switch
    {
        Strength => points.Strength, Constitution => points.Constitution, Dexterity => points.Dexterity, Intelligence => points.Intelligence, Willpower => points.Willpower,
        Perception => points.Perception, Luck => points.Luck, Hp => points.Hp, Mana => points.Mana, Stamina => points.Stamina, _ => null
    } ?? 0;
    public static StatPoints With(StatPoints points, string stat, long value)
    {
        long? kept = value == 0 ? null : value;
        return stat switch
        {
            Strength => points with { Strength = kept }, Constitution => points with { Constitution = kept }, Dexterity => points with { Dexterity = kept }, Intelligence => points with { Intelligence = kept },
            Willpower => points with { Willpower = kept }, Perception => points with { Perception = kept }, Luck => points with { Luck = kept }, Hp => points with { Hp = kept }, Mana => points with { Mana = kept },
            Stamina => points with { Stamina = kept }, _ => throw new InvalidDataException($"Неизвестная характеристика «{stat}».")
        };
    }
    public static StatPoints Add(StatPoints a, StatPoints b) => All.Aggregate(a, (sum, stat) => With(sum, stat, Get(a, stat) + Get(b, stat)));
    public static long Total(StatPoints? points) => All.Sum(stat => Get(points, stat));

    // ---------- Levels ----------
    /// <summary>Experience a level begins at: 100 to the second, 200 more to the third, 300 more to the fourth and so on.</summary>
    public static long XpAt(long level) => 50 * (Math.Clamp(level, 1, MaxLevel) - 1) * Math.Clamp(level, 1, MaxLevel);
    public static long LevelAt(long xp)
    {
        var level = (long)((1 + Math.Sqrt(1 + Math.Max(0, xp) / 12.5)) / 2);
        while (level < MaxLevel && XpAt(level + 1) <= xp) level++;
        while (level > 1 && XpAt(level) > xp) level--;
        return Math.Clamp(level, 1, MaxLevel);
    }
    /// <summary>How far the hero is into its level: gained, needed. At the last level nothing more is needed.</summary>
    public static (long Into, long Needed) Progress(long xp)
    {
        var level = LevelAt(xp); return level >= MaxLevel ? (0, 0) : (Math.Max(0, xp) - XpAt(level), XpAt(level + 1) - XpAt(level));
    }
    public static long PointsAt(long level) => StartPoints + PointsPerLevel * (Math.Clamp(level, 1, MaxLevel) - 1);
    public static long Free(long level, StatPoints? spent) => Math.Max(0, PointsAt(level) - Total(spent));
    /// <summary>Why these points cannot be put in, or null when they can.</summary>
    public static string? CannotSpend(long level, StatPoints? spent, StatPoints more)
    {
        if (All.Any(stat => Get(more, stat) < 0)) return "Вложенные очки так не вернуть.";
        var asked = Total(more);
        if (asked == 0) return "Очки не распределены.";
        if (asked > Free(level, spent)) return $"Не хватает очков: нужно {asked}, свободно {Free(level, spent)}.";
        return Stats.FirstOrDefault(stat => StartStat + Get(spent, stat) + Get(more, stat) > MaxStat) is { } over ? $"{Name(over)} не бывает выше {MaxStat}." : null;
    }

    // ---------- Experience for a fight ----------
    /// <summary>An enemy this many levels below the hero teaches this many times less; each level in between takes its even part of it.</summary>
    public const double WeakGap = 9, WeakTimes = 5, BonusPerLevel = .1, MostBonus = .5;
    /// <summary>An enemy whose experience the author has not set gives a point for so much harm.</summary>
    public const double HarmPerXp = 10;
    /// <summary>What an enemy's experience is worth to a hero of this level. An enemy whose level nobody has set counts as one of the first.</summary>
    public static double XpFactor(long heroLevel, long? enemyLevel)
    {
        var below = heroLevel - (enemyLevel ?? 1);
        return below > 0 ? Math.Pow(WeakTimes, -below / WeakGap) : 1 + Math.Min(MostBonus, -below * BonusPerLevel);
    }
    /// <summary>
    /// Experience for a blow: the enemy's reward is spread over its health. Harm is what the hero has taken from it before the blow and after it,
    /// so the rounded parts of a fight add up to the whole.
    /// </summary>
    public static long HarmXp(long reward, double harmBefore, double harmAfter, double maxHp, long heroLevel, long? enemyLevel)
    {
        var worth = (reward > 0 ? reward : maxHp / HarmPerXp) * XpFactor(heroLevel, enemyLevel);
        long Upto(double harm) => (long)Math.Round(worth * Math.Clamp(harm / Math.Max(1, maxHp) + 1e-9, 0, 1), MidpointRounding.AwayFromZero);
        return Math.Max(0, Upto(harmAfter) - Upto(harmBefore));
    }

    // ---------- What the points do ----------
    public static double MaxHp(double heroHp, long level, StatPoints? spent, StatPoints? bonus = null) =>
        Math.Min(1000000, heroHp + HpPerLevel * (level - 1) + HpPerConstitution * Value(spent, bonus, Constitution) + HpPerPoint * Get(spent, Hp)); // The most a save can hold.
    public static double MaxMana(StatPoints? spent, StatPoints? bonus = null) =>
        ManaBase + 6 * Value(spent, bonus, Intelligence) + 2 * Value(spent, bonus, Willpower) + ManaPerPoint * Get(spent, Mana);
    public static double MaxStamina(StatPoints? spent, StatPoints? bonus = null) => StaminaBase + 3 * Value(spent, bonus, Constitution) + StaminaPerPoint * Get(spent, Stamina);
    /// <summary>A stat as it counts: where everybody starts, what the player put in, what a profession adds.</summary>
    public static long Value(StatPoints? spent, StatPoints? bonus, string stat) => StartStat + Get(spent, stat) + Get(bonus, stat);

    /// <summary>What armour weighs on the body: how much it slows, how much of a blow it takes.</summary>
    public static (double Slow, double Absorb) Weight(string? weight) => weight switch { "light" => (0, .08), "medium" => (.10, .20), "heavy" => (.25, .35), _ => (0, 0) };
    public static string WeightName(string? weight) => weight switch { "light" => "лёгкая", "medium" => "средняя", "heavy" => "тяжёлая", _ => "без веса" };

    /// <summary>How well the body jumps, 0..1: dexterity counts for more, constitution for less; 1 only with both at their ceiling.</summary>
    private static double Spring(StatPoints? spent, StatPoints? bonus) => (.6 * Math.Clamp(Value(spent, bonus, Dexterity) - StartStat, 0, MaxStat - StartStat) + .4 * Math.Clamp(Value(spent, bonus, Constitution) - StartStat, 0, MaxStat - StartStat)) / (MaxStat - StartStat);
    /// <summary>The highest thing that can ever be jumped over and the farthest jump at a run, metres: under every cliff (2.5 m), whatever the points.</summary>
    public const double HighestHop = 2.3, FarthestHop = 4;
    /// <summary>A jump: metres covered at a run, and the height of what is cleared. Armour shortens it.</summary>
    public static (double Metres, double Clears) Hop(StatPoints? spent, StatPoints? bonus, string? weight)
    {
        double spring = Spring(spent, bonus), slow = 1 - Weight(weight).Slow, first = GameWorld.HopMetres * GameWorld.SprintFactor;
        return ((first + (FarthestHop - first) * spring) * slow, GameWorld.HopClears + (HighestHop - GameWorld.HopClears) * spring * slow);
    }
    /// <summary>A quick step out of a blow's way: metres and stamina. Heavy armour makes it shorter and dearer.</summary>
    public static (double Metres, double Cost) QuickStep(StatPoints? spent, StatPoints? bonus, string? weight)
    {
        var slow = Weight(weight).Slow; return ((1.5 + .9 * Math.Clamp((Value(spent, bonus, Dexterity) - StartStat) / (double)(MaxStat - StartStat), 0, 1)) * (1 - slow * 1.2), 10 * (1 + slow * 2));
    }

    /// <summary>What a weapon's blow is multiplied by. A staff or a drum strikes by the mind, and dexterity does not weaken it.</summary>
    public static double WeaponPower(StatPoints? spent, StatPoints? bonus, string? damageStat, bool shot) => damageStat switch
    {
        Intelligence or Willpower => 1 + Value(spent, bonus, damageStat) / 50.0,
        _ => (1 + Value(spent, bonus, Strength) / (shot ? 100.0 : 50.0)) * (1 - .0025 * Value(spent, bonus, Dexterity))
    };
    public static double SkillPower(StatPoints? spent, StatPoints? bonus = null) => 1 + Value(spent, bonus, Intelligence) / 50.0;
    public static double Speed(StatPoints? spent, StatPoints? bonus, string? weight, double compensation = 0)
    {
        var slow = (Weight(weight).Slow + .0025 * Math.Max(0, Value(spent, bonus, Constitution) - FreeConstitution)) * (1 - Math.Clamp(compensation, 0, 1));
        return (1 + .01 * Value(spent, bonus, Dexterity)) * (1 - Math.Clamp(slow, 0, .9));
    }

    // ---------- Requirements ----------
    public readonly record struct Need(string Stat, long Needed, long Have) { public bool Met => Have >= Needed; }
    /// <summary>What a thing asks for. The hero's own points and professions count; what things give does not, or one thing would open another.</summary>
    public static IReadOnlyList<Need> Needs(ItemDefinition item, StatPoints? spent, StatPoints? bonus = null) =>
        [.. Stats.Where(stat => Get(item.Requirements, stat) > 0).Select(stat => new Need(stat, Get(item.Requirements, stat), Value(spent, bonus, stat)))];
    /// <summary>Why the hero cannot wear it, or null.</summary>
    public static string? CannotWear(ItemDefinition item, StatPoints? spent, StatPoints? bonus = null)
    {
        var missing = Needs(item, spent, bonus).Where(n => !n.Met).Select(n => $"{Name(n.Stat)} {n.Needed} (у вас {n.Have})").ToList();
        return missing.Count == 0 ? null : $"Не хватает для «{item.Name}»: {string.Join(", ", missing)}.";
    }

    // ---------- Things of mages ----------
    /// <summary>What the things worn do for magic: how much more healing gives, how much mana they add, which share of its cost they spare (never all of it).</summary>
    public readonly record struct Magic(double Heals, double Mana, double Saving);
    public static Magic MagicOf(IEnumerable<ItemDefinition> worn) { var things = worn.ToList(); return new(things.Sum(i => i.HealPower ?? 0), things.Sum(i => i.ManaBonus ?? 0), Math.Min(.75, things.Sum(i => i.SpellSaving ?? 0))); }

    // ---------- The whole hero, and one thing against another ----------
    public sealed record Worn(ItemDefinition? MainHand, ItemDefinition? OffHand, ItemDefinition? Body, ItemDefinition? Head, ItemDefinition? Hands = null)
    {
        public IEnumerable<ItemDefinition> Things => new[] { MainHand, OffHand, Body, Head, Hands }.OfType<ItemDefinition>();
        public ItemDefinition? In(string slot) => slot switch { EquipmentSlots.MainHand => MainHand, EquipmentSlots.OffHand => OffHand, EquipmentSlots.Body => Body, EquipmentSlots.Head => Head, EquipmentSlots.Hands => Hands, _ => null };
        /// <summary>What would be worn after putting the thing on: a two-handed weapon empties the left hand, something in the left takes it away.</summary>
        public Worn Wearing(ItemDefinition item) => EquipmentSlots.Of(item) switch
        {
            EquipmentSlots.MainHand => this with { MainHand = item, OffHand = item.TwoHanded == true ? null : OffHand },
            EquipmentSlots.OffHand => this with { OffHand = item, MainHand = MainHand?.TwoHanded == true ? null : MainHand },
            EquipmentSlots.Body => this with { Body = item }, EquipmentSlots.Head => this with { Head = item }, EquipmentSlots.Hands => this with { Hands = item }, _ => this
        };
        public static Worn Of(GameWorldState world, IReadOnlyList<ItemDefinition> items)
        {
            ItemDefinition? Item(string? id) => id is null ? null : items.FirstOrDefault(i => i.Id == id) ?? TheEnd.Runtime.Library.SmithGoods.Find(id);
            return new(Item(world.EquippedWeaponId), Item(world.EquippedOffHandId), Item(world.EquippedArmorId), Item(world.EquippedHeadId), Item(world.EquippedHandsId));
        }
    }
    /// <summary>Damage, AttackSeconds and Reach are of the weapon's first attack, the one the right button strikes with.</summary>
    public sealed record Sheet(double MaxHp, double MaxMana, double MaxStamina, double Damage, double AttackSeconds, double Reach, double Armor, double Absorb, double Speed, double MoveSpeed, double SkillPower)
    {
        /// <summary>The jump at a run, the height it clears and the quick step, metres.</summary>
        public double Jump { get; init; }
        public double Clears { get; init; }
        public double Step { get; init; }
        /// <summary>How strong healing is, 1 with nothing worn for it, and the share of a skill's mana spared.</summary>
        public double Heals { get; init; } = 1;
        public double Saves { get; init; }
        public double DamagePerSecond => Damage / Math.Max(.01, AttackSeconds);
        /// <summary>The share of an ordinary blow that does not reach the hero.</summary>
        public double Protection => 1 - 100 / (100 + Armor) * (1 - Absorb);
    }
    public static Sheet Of(CharacterDefinition hero, long level, StatPoints? spent, Worn worn, StatPoints? bonus = null, double compensation = 0)
    {
        var magic = MagicOf(worn.Things); var attack = MeleeTrace.Attacks(worn.MainHand, hero.Attack)[0]; var speed = Speed(spent, bonus, worn.Body?.Weight, compensation);
        return new(MaxHp(hero.MaxHp, level, spent, bonus), MaxMana(spent, bonus) + magic.Mana, MaxStamina(spent, bonus),
            attack.Damage * WeaponPower(spent, bonus, worn.MainHand?.DamageStat, attack.Type == GameWorld.Shot), (attack.WindupMs + (attack.Type == GameWorld.Shot ? 0 : attack.ActiveMs) + attack.RecoveryMs) / 1000 / speed, attack.Reach,
            hero.Armor + worn.Things.Sum(i => i.Armor ?? 0), Weight(worn.Body?.Weight).Absorb, speed, hero.MoveSpeed * speed, SkillPower(spent, bonus)) { Heals = 1 + magic.Heals, Saves = magic.Saving, Jump = Hop(spent, bonus, worn.Body?.Weight).Metres, Clears = Hop(spent, bonus, worn.Body?.Weight).Clears, Step = QuickStep(spent, bonus, worn.Body?.Weight).Metres };
    }
    /// <summary>One line of a comparison. Better: 1 for a gain, -1 for a loss, 0 for no change.</summary>
    public readonly record struct Row(string Name, string Before, string After, string Change, int Better);
    public static IReadOnlyList<Row> Compare(Sheet now, Sheet then)
    {
        static string Text(double v, string unit) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + unit;
        Row Line(string name, double a, double b, string unit = "", double scale = 1, int digits = 1, bool less = false)
        {
            a = Math.Round(a * scale, digits); b = Math.Round(b * scale, digits); var change = Math.Round(b - a, digits);
            return new(name, Text(a, unit), Text(b, unit), change == 0 ? "" : (change > 0 ? "+" : "−") + Text(Math.Abs(change), unit), change == 0 ? 0 : change > 0 != less ? 1 : -1);
        }
        return
        [
            Line("Здоровье", now.MaxHp, then.MaxHp), Line("Мана", now.MaxMana, then.MaxMana), Line("Стамина", now.MaxStamina, then.MaxStamina),
            Line("Урон удара", now.Damage, then.Damage), Line("Время удара", now.AttackSeconds, then.AttackSeconds, " с", digits: 2, less: true), Line("Урон в секунду", now.DamagePerSecond, then.DamagePerSecond),
            Line("Дальность", now.Reach, then.Reach, " м"), Line("Сила умений", now.SkillPower, then.SkillPower, "%", 100, 0),
            Line("Сила лечения", now.Heals, then.Heals, "%", 100, 0), Line("Экономия маны", now.Saves, then.Saves, "%", 100, 0),
            Line("Броня", now.Armor, then.Armor), Line("Защита от удара", now.Protection, then.Protection, "%", 100, 0), Line("Скорость бега", now.MoveSpeed, then.MoveSpeed, " м/с", digits: 2),
            Line("Прыжок в длину", now.Jump, then.Jump, " м", digits: 2), Line("Прыжок в высоту", now.Clears, then.Clears, " м", digits: 2), Line("Отскок", now.Step, then.Step, " м", digits: 2)
        ];
    }
}
