using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>What the content panels do with definitions, kept apart from the windows: new records with sensible values, copies, search and problems.</summary>
public static class ContentAuthoring
{
    private static readonly AttackProfile Fists = new() { Damage = 5, Range = 1.3, ArcDegrees = 90, WindupMs = 250, ActiveMs = 120, RecoveryMs = 350 };
    private static readonly AttackProfile Blade = new() { Damage = 12, Range = 1.6, ArcDegrees = 100, WindupMs = 200, ActiveMs = 120, RecoveryMs = 300 };

    /// <summary>All definitions share one ID space.</summary>
    public static HashSet<string> AllIds(ProjectDocument p) =>
        [.. p.Items.Select(x => x.Id), .. p.Characters.Select(x => x.Id), .. p.Arenas.Select(x => x.Id), .. p.Quests.Select(x => x.Id), .. p.Skills.Select(x => x.Id), .. p.Zones.Select(x => x.Id), .. p.QuestInteractions.Select(x => x.Id), .. p.DynamicQuestTemplates.Select(x => x.Id), .. p.Dialogues.Select(x => x.Id), .. p.NpcArchetypes.Select(x => x.Id), .. p.Settlements.Select(x => x.Id), .. p.SpawnSources.Select(x => x.Id), .. p.Habitats.Select(x => x.Id), .. p.Walls.Select(x => x.Id)];

    public static string NewId(ProjectDocument p, string prefix)
    {
        var used = AllIds(p);
        for (var n = 1; ; n++)
        {
            var id = $"{prefix}_{n}";
            if (!used.Contains(id)) return id;
        }
    }
    /// <summary>"Страж", then "Страж 2": the name does not have to be unique, but a list of equal names is useless.</summary>
    private static string FreeName(IEnumerable<string> names, string name)
    {
        var used = names.ToHashSet(StringComparer.Ordinal);
        if (!used.Contains(name)) return name;
        for (var n = 2; ; n++) if (!used.Contains($"{name} {n}")) return $"{name} {n}";
    }

    public static CharacterDefinition NewCharacter(ProjectDocument p, string role = "neutral", string? look = null) => new()
    {
        MotionSet = look,
        Id = NewId(p, "char"), Name = FreeName(p.Characters.Select(c => c.Name), role switch { "player" => "Герой", "hostile" => "Новый враг", _ => "Новый персонаж" }), Role = role,
        MaxHp = role == "player" ? 100 : 50, Armor = 0, MoveSpeed = role == "player" ? 5 : 3, AggroRadius = role == "hostile" ? 8 : 0, Level = role == "hostile" ? 1 : null, RewardGold = 0, RewardXp = role == "hostile" ? 10 : 0, Attack = Fists
    };
    /// <summary>The people a village is settled with: their looks and who they are; name, character and trade each gets when born.</summary>
    public static readonly (string Name, string Look, bool Woman)[] VillagePeople = [("Житель деревни", "look:citizen", false), ("Житель в плаще", "look:trader", false), ("Жительница деревни", "look:scout", true)];
    /// <summary>One of <see cref="VillagePeople"/>, the one this world has already or a new one.</summary>
    public static CharacterDefinition Villager(ProjectDocument p, (string Name, string Look, bool Woman) who)
    {
        var role = who.Woman ? GameWorld.VillageWomanRole : GameWorld.VillagerRole; if (p.Characters.Find(c => c.SocialRole == role && c.MotionSet == who.Look) is { } known) return known;
        var made = NewCharacter(p, "neutral", who.Look); return made with { Name = p.Characters.Any(c => c.Name == who.Name) ? made.Name : who.Name, SocialRole = role, MaxHp = 60, MoveSpeed = 2.6 };
    }
    /// <summary>What a wolf has on it: fat, a hide, two fangs.</summary>
    public static readonly string[] WolfLoot = ["m_fat", "m_hide", "m_fang", "m_fang"];
    /// <summary>A wolf ready to be let into the wood: grey, black (stronger) or white (the strongest).</summary>
    public static CharacterDefinition NewWolf(ProjectDocument p, string look)
    {
        var (hp, bite, level, xp) = look switch { "beast:wolf_black" => (60, 12, 2, 45), "beast:wolf_white" => (75, 14, 3, 60), _ => (45, 9, 1, 30) };
        return NewCharacter(p, "hostile", look) with
        {
            Name = FreeName(p.Characters.Select(c => c.Name), TheEnd.Runtime.Library.Beasts.All.FirstOrDefault(b => b.MotionSet == look).Name ?? "Волк"), MaxHp = hp, MoveSpeed = 5.5, AggroRadius = 0, Level = level, RewardXp = xp, Mass = 45, SocialRole = "wildlife", LootItemIds = [.. WolfLoot.Where(id => p.Items.Any(i => i.Id == id))],
            Stats = new() { Strength = level + 5, Dexterity = 9, Constitution = level + 5, Perception = 9, Intelligence = 3, Willpower = 5, Luck = 5 }, Nature = new() { Aggression = 30 + level * 5, Appetite = 100 },
            Attack = new() { Damage = bite, Range = 1, ArcDegrees = 80, WindupMs = 420, ActiveMs = 220, RecoveryMs = 450 }
        };
    }
    public static readonly string[] HareLoot = ["m_hide"];
    /// <summary>A hare: quick, weak and afraid of everybody; the food of wolves.</summary>
    public static CharacterDefinition NewHare(ProjectDocument p) => NewCharacter(p, "hostile", "beast:hare_grey") with
    {
        Name = FreeName(p.Characters.Select(c => c.Name), "Серый заяц"), MaxHp = 12, MoveSpeed = 6.2, AggroRadius = 0, Level = 1, RewardXp = 3, Mass = 4, SocialRole = "wildlife", LootItemIds = [.. HareLoot.Where(id => p.Items.Any(i => i.Id == id))],
        Stats = new() { Strength = 1, Dexterity = 5, Constitution = 5, Perception = 12, Intelligence = 2, Willpower = 1, Luck = 8 }, Nature = new() { Aggression = 0, Appetite = 100 },
        Attack = new() { Damage = 1, Range = .5, ArcDegrees = 60, WindupMs = 300, ActiveMs = 100, RecoveryMs = 400 }
    };
    /// <summary>What can be taken from an animal of this look.</summary>
    public static string[] LootOf(string look) => Beasts.KindOf(Beasts.BeastOf(look) ?? "") switch { "hare" or "fox" => HareLoot, "deer" => ["m_hide", "m_hide"], "boar" => ["m_fat", "m_hide", "m_fang", "m_fang"], "bear" => ["m_fat", "m_fat", "m_hide", "m_hide", "m_fang", "m_fang"], "wolf" => WolfLoot, _ => [] };
    /// <summary>An animal ready to be let out: its strength, speed and temper are like its kind's.</summary>
    public static CharacterDefinition NewBeast(ProjectDocument p, string look)
    {
        CharacterDefinition Of(double hp, double speed, double mass, long level, long xp, long[] stats, double bite, double range, long windup) => NewCharacter(p, "hostile", look) with
        {
            Name = FreeName(p.Characters.Select(c => c.Name), Beasts.All.FirstOrDefault(b => b.MotionSet == look).Name ?? "Зверь"), MaxHp = hp, MoveSpeed = speed, AggroRadius = 0, Level = level, RewardXp = xp, Mass = mass, SocialRole = "wildlife", LootItemIds = [.. LootOf(look).Where(id => p.Items.Any(i => i.Id == id))],
            Stats = new() { Strength = stats[0], Dexterity = stats[1], Constitution = stats[2], Perception = stats[3], Intelligence = 2, Willpower = stats[4], Luck = 5 }, Nature = new() { Aggression = Beasts.LifeOf(Beasts.KindOf(Beasts.BeastOf(look)!)).Aggression, Appetite = 100 },
            Attack = new() { Damage = bite, Range = range, ArcDegrees = 80, WindupMs = windup, ActiveMs = 220, RecoveryMs = 550 }
        };
        // One of a farm: nobody's enemy, and nothing is learnt or taken from it.
        CharacterDefinition Tame(double hp, double speed, double mass) => Of(hp, speed, mass, 1, 0, [5, 5, 5, 5, 5], 1, .5, 400) with { Role = "neutral" };
        return look switch
        {
            "beast:hare_grey" => NewHare(p),
            "beast:deer_stag" => Of(75, 6.4, 180, 2, 25, [8, 7, 7, 11, 5], 13, 1.2, 420),
            "beast:deer_doe" => Of(45, 6.6, 90, 1, 12, [4, 8, 5, 12, 2], 3, .8, 400),
            "beast:boar_brown" => Of(110, 5.2, 110, 3, 55, [9, 5, 10, 6, 9], 15, 1.1, 520),
            "beast:fox_red" => Of(25, 5.9, 8, 1, 10, [3, 10, 4, 11, 3], 5, .8, 350),
            "beast:bear_brown" => Of(240, 5, 300, 6, 160, [14, 5, 14, 7, 12], 26, 2, 620),
            "beast:dog_mutt" => Tame(40, 5.5, 20), "beast:cat_tabby" => Tame(12, 5, 4), "beast:hen_brown" => Tame(6, 3, 2), "beast:rooster_red" => Tame(8, 3.5, 3),
            "beast:cow_spotted" => Tame(120, 3, 500), "beast:pig_pink" => Tame(70, 3.5, 120), "beast:sheep_white" => Tame(45, 4, 60),
            _ when Beasts.KindOf(Beasts.BeastOf(look) ?? "") == "horse" => Tame(140, 7, 450), "beast:donkey_grey" => Tame(90, 5, 200), _ when Beasts.KindOf(Beasts.BeastOf(look) ?? "") == "foal" => Tame(50, 6, 90),
            "beast:viper_sand" => Of(18, 3.4, 2, 2, 18, [3, 10, 3, 8, 6], 11, .7, 300), "beast:cobra_black" => Of(28, 3.6, 4, 3, 30, [4, 11, 4, 9, 8], 16, .9, 340),
            "beast:scorpion_amber" => Of(22, 2.8, 2, 2, 16, [4, 7, 6, 6, 6], 9, .6, 340), "beast:scorpion_black" => Of(34, 2.9, 3, 3, 28, [5, 7, 8, 6, 7], 14, .65, 360),
            "beast:lizard_sand" => Of(8, 5.2, 1, 1, 4, [2, 11, 2, 10, 2], 2, .5, 300), "beast:monitor_grey" => Of(85, 4.4, 45, 3, 45, [8, 6, 9, 7, 8], 14, 1, 460),
            _ => NewWolf(p, look)
        };
    }
    public static readonly string[] HabitatColors = ["#e0a04a", "#6fc3df", "#9ad06a", "#d07ac0", "#e06a5a", "#b8a0ff"];
    /// <summary>Land for animals, still to be painted; the animals that live in it are chosen in its panel.</summary>
    public static HabitatDefinition NewHabitat(ProjectDocument p) => new()
    {
        Id = NewId(p, "habitat"), Name = FreeName(p.Habitats.Select(h => h.Name), "Ареал"), Color = HabitatColors[p.Habitats.Count % HabitatColors.Length], Range = [], Den = [], Members = [], Breeds = true
    };
    public static ItemDefinition NewItem(ProjectDocument p, string kind) => new()
    {
        Id = NewId(p, kind == "weapon" ? "weapon" : kind == "armor" ? "armor" : "item"),
        Name = FreeName(p.Items.Select(i => i.Name), kind switch { "weapon" => "Новое оружие", "armor" => "Новая броня", "consumable" => "Новое зелье", "quest" => "Квестовый предмет", _ => "Новый материал" }),
        Kind = kind, Price = 0, Attack = kind == "weapon" ? Blade : null, Armor = kind == "armor" ? 2 : null, Heal = kind == "consumable" ? 25 : null
    };
    /// <summary>There is one hero: a copy of the hero is an ordinary character.</summary>
    public static CharacterDefinition Copy(ProjectDocument p, CharacterDefinition c) => c with { Id = NewId(p, "char"), Name = FreeName(p.Characters.Select(x => x.Name), c.Name), Role = c.Role == "player" ? "neutral" : c.Role };
    /// <summary>What making this character the hero would change for the author; empty when nothing depends on it.</summary>
    public static List<string> HeroConsequences(ProjectDocument p, CharacterDefinition c)
    {
        var result = new List<string>();
        if (c.Role == "hostile") result.Add("перестанет быть врагом");
        var placed = PlacedCount(p, c.Id);
        if (placed > 0) result.Add($"на карте стоит {placed} шт.: они станут союзниками");
        result.AddRange(GameplayRules.Usages(p, c.Id).Where(u => !u.StartsWith("объект на карте", StringComparison.Ordinal)).Select(u => "используется: " + u));
        return result;
    }
    public static ItemDefinition Copy(ProjectDocument p, ItemDefinition i) => i with { Id = NewId(p, i.Kind == "weapon" ? "weapon" : i.Kind == "armor" ? "armor" : "item"), Name = FreeName(p.Items.Select(x => x.Name), i.Name) };

    /// <summary>What a trader says until the author writes better: the goods, the news, work, and a way out.</summary>
    public static DialogueDefinition NewTraderDialogue(ProjectDocument p, CharacterDefinition trader)
    {
        List<DialogueChoice> asks =
        [
            new() { Id = "goods", Text = "Да, покажи товары.", ActionType = "open_shop" },
            new() { Id = "news", Text = "Что интересного тут происходит?", NextNodeId = "news" },
            new() { Id = "work", Text = "Есть вариант заработать?", NextNodeId = "work" },
            new() { Id = "leave", Text = "Прости, я просто проходил мимо.", ActionType = "close" }
        ];
        return new()
        {
            Id = NewId(p, "dlg"), Name = FreeName(p.Dialogues.Select(d => d.Name), "Разговор: " + trader.Name), NpcCharacterId = trader.Id, StartNodeId = "start",
            Nodes =
            [
                new() { Id = "start", Speaker = "npc", Text = "Привет. Ты что-то купить хочешь или так, языком потрепать?", Choices = asks },
                new() { Id = "news", Speaker = "npc", Text = "Да всё тихо пока. Что ещё?", Choices = [.. asks.Where(a => a.Id != "news")] },
                new() { Id = "work", Speaker = "npc", Text = "Сейчас ничего нет. Загляни позже. Что ещё?", Choices = [.. asks.Where(a => a.Id != "work")] }
            ]
        };
    }

    public static DialogueDefinition NewDialogue(ProjectDocument p, string? npcId = null) => new()
    {
        Id = NewId(p, "dlg"),
        Name = FreeName(p.Dialogues.Select(d => d.Name), "Новый диалог"),
        NpcCharacterId = npcId ?? p.Characters.FirstOrDefault(c => c.Role != "player")?.Id,
        StartNodeId = "start",
        Nodes =
        [
            new DialogueNode
            {
                Id = "start",
                Speaker = "npc",
                Text = "Приветствую, путник! Чем могу помочь?",
                FallbackText = "Приветствую!",
                Choices =
                [
                    new DialogueChoice { Id = "choice_1", Text = "До встречи.", ActionType = "close" }
                ]
            }
        ]
    };

    public static SettlementDefinition NewSettlement(ProjectDocument p) => new()
    {
        Id = NewId(p, "settlement"),
        Name = FreeName(p.Settlements.Select(s => s.Name), "Новое поселение"),
        ZoneId = p.Zones.FirstOrDefault()?.Id,
        AllowAutomaticReplacement = true,
        Vacancies = []
    };

    public static NpcArchetypeDefinition NewArchetype(ProjectDocument p, CharacterDefinition? source = null) => new()
    {
        Id = NewId(p, "archetype"),
        Name = source is not null ? $"Шаблон: {source.Name}" : FreeName(p.NpcArchetypes.Select(a => a.Name), "Новый шаблон жителя"),
        Role = source?.Role ?? "neutral",
        AutonomyMode = source?.AutonomyMode ?? "autonomous",
        MortalityPolicy = source?.MortalityPolicy ?? "permanent_death",
        RespawnSeconds = source?.RespawnSeconds,
        BaseCharacterId = source?.Id,
        PreferredJobs = source?.PreferredJobs != null ? [.. source.PreferredJobs] : [],
        DislikedJobs = source?.DislikedJobs != null ? [.. source.DislikedJobs] : [],
        Personality = source?.Personality ?? new NpcPersonalityProfile
        {
            Courage = 50, Greed = 30, Honesty = 70, Sociability = 60,
            Industriousness = 65, Curiosity = 45, Loyalty = 60, Suspicion = 30,
            PersonalGoal = "Мирная жизнь в поселении"
        },
        Capabilities = source?.Capabilities ?? new NpcCapabilities
        {
            CanChangeJob = true, CanRelocate = true, CanFormRelationships = true,
            CanSpreadRumors = true, CanLie = false, CanBreakSchedule = false,
            CanAbandonRole = false, IsScriptCritical = false
        },
        DefaultSchedule = source?.Schedule != null && source.Schedule.Count > 0 ? [.. source.Schedule.Select(s => s with { })] :
        [
            new NpcScheduleEntry { Id = "s_work", StartHour = 8, EndHour = 18, Activity = "work" },
            new NpcScheduleEntry { Id = "s_rest", StartHour = 18, EndHour = 22, Activity = "rest" },
            new NpcScheduleEntry { Id = "s_sleep", StartHour = 22, EndHour = 8, Activity = "sleep" }
        ]
    };

    public static NpcArchetypeDefinition NewCastleGuardArchetype(ProjectDocument p, string name = "Стражник замка (строгие правила)") => new()
    {
        Id = NewId(p, "arch_guard"),
        Name = FreeName(p.NpcArchetypes.Select(a => a.Name), name),
        Role = "guard",
        AutonomyMode = "scripted",
        MortalityPolicy = "script_controlled",
        RespawnSeconds = 60,
        BaseCharacterId = null,
        PreferredJobs = ["guard"],
        DislikedJobs = ["citizen", "merchant", "farmer"],
        Personality = new NpcPersonalityProfile
        {
            Courage = 85, Greed = 15, Honesty = 75, Sociability = 20,
            Industriousness = 80, Curiosity = 20, Loyalty = 90, Suspicion = 60,
            PersonalGoal = "Охрана замка и безупречное несение караула"
        },
        Capabilities = new NpcCapabilities
        {
            CanChangeJob = false, CanRelocate = false, CanFormRelationships = false,
            CanSpreadRumors = false, CanLie = false, CanBreakSchedule = false,
            CanAbandonRole = false, IsScriptCritical = true
        },
        DefaultSchedule =
        [
            new NpcScheduleEntry { Id = "guard_patrol_day", StartHour = 8, EndHour = 20, Activity = "work" },
            new NpcScheduleEntry { Id = "guard_rest", StartHour = 20, EndHour = 22, Activity = "rest" },
            new NpcScheduleEntry { Id = "guard_sleep", StartHour = 22, EndHour = 8, Activity = "sleep" }
        ]
    };

    public static NpcArchetypeDefinition NewVillageResidentArchetype(ProjectDocument p, string name = "Житель деревни (полная симуляция)") => new()
    {
        Id = NewId(p, "arch_villager"),
        Name = FreeName(p.NpcArchetypes.Select(a => a.Name), name),
        Role = "citizen",
        AutonomyMode = "autonomous",
        MortalityPolicy = "permanent_death",
        RespawnSeconds = null,
        BaseCharacterId = null,
        PreferredJobs = ["citizen", "farmer", "baker"],
        DislikedJobs = ["bandit"],
        Personality = new NpcPersonalityProfile
        {
            Courage = 45, Greed = 35, Honesty = 70, Sociability = 75,
            Industriousness = 65, Curiosity = 60, Loyalty = 60, Suspicion = 30,
            PersonalGoal = "Процветание деревни и мирная общинная жизнь"
        },
        Capabilities = new NpcCapabilities
        {
            CanChangeJob = true, CanRelocate = true, CanFormRelationships = true,
            CanSpreadRumors = true, CanLie = false, CanBreakSchedule = true,
            CanAbandonRole = false, IsScriptCritical = false
        },
        DefaultSchedule =
        [
            new NpcScheduleEntry { Id = "village_work", StartHour = 7, EndHour = 18, Activity = "work" },
            new NpcScheduleEntry { Id = "village_socialize", StartHour = 18, EndHour = 22, Activity = "socialize" },
            new NpcScheduleEntry { Id = "village_sleep", StartHour = 22, EndHour = 7, Activity = "sleep" }
        ]
    };

    public static SpawnSourceDefinition NewSpawnSource(ProjectDocument p) => new()
    {
        Id = NewId(p, "spawner"),
        Name = FreeName(p.SpawnSources.Select(s => s.Name), "Точка спавна"),
        Kind = "zone",
        X = 32,
        Z = 32,
        Radius = 6,
        MinAlive = 0,
        MaxAlive = 3,
        CooldownSeconds = 10,
        RespawnPolicy = "timed_respawn",
        RespawnDelaySeconds = 30,
        SafeRadiusFromPlayer = 4,
        Entries = p.Characters.FirstOrDefault(c => c.Role == "hostile") is { } host
            ? [new SpawnSourceEntry { Id = "entry_1", CharacterId = host.Id, Weight = 1 }]
            : []
    };

    public static bool Matches(string search, string id, string name)
    {
        var text = search.Trim();
        return text.Length == 0 || id.Contains(text, StringComparison.OrdinalIgnoreCase) || name.Contains(text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Publish errors and warnings that name this definition.</summary>
    public static List<Diagnostic> Problems(ProjectDocument p, string section, string id)
    {
        var report = GameplayRules.Diagnose(p);
        return [.. report.Errors.Concat(report.Warnings).Where(d => d.Path.StartsWith($"{section}[{id}]", StringComparison.Ordinal))];
    }

    /// <summary>Copies of a character on the map: they all share its definition and look.</summary>
    public static int PlacedCount(ProjectDocument p, string characterId) =>
        p.Placements.Count(x => x.Kind == "npc" && (x.Overrides?.Links?.DefinitionId ?? p.Prefabs.SingleOrDefault(f => f.Id == x.PrefabId)?.Components.Links?.DefinitionId) == characterId);

    /// <summary>P3 isolated 1-day demographic & social simulation: advances a sandbox copy of GameWorld without touching the authoring document.</summary>
    public static DaySimulationReport SimulateOneDay(ProjectDocument project, int days = 1, ulong seed = 42)
    {
        var world = new GameWorld(project, seed: seed);
        var startDay = world.WorldDay;
        var startHour = world.WorldHour;
        var events = new List<string>();

        var ticksToRun = days * 24 * GameWorld.TicksPerHour;
        for (var i = 0; i < ticksToRun; i++)
        {
            world.Step();
        }

        var state = world.State();
        foreach (var log in state.Log)
        {
            events.Add($"[Т={log.Tick}] {log.Text}");
        }

        var settlements = state.Settlements.Select(s => new SettlementSimulationSummary
        {
            SettlementId = s.SettlementId,
            Name = s.Name,
            TotalVacancies = s.Vacancies.Count,
            FilledVacancies = s.Vacancies.Count(v => !string.IsNullOrEmpty(v.HolderCharacterId)),
            OpenVacancies = s.OpenVacancyIds.Count,
            NeededRole = s.NeededRole,
            Prosperity = s.Prosperity,
            FoodSupply = s.FoodSupply,
            DefenseLevel = s.DefenseLevel,
            Morale = s.Morale
        }).ToList();

        var npcs = state.NpcSocialStates.Select(n => new NpcSimulationSummary
        {
            NpcId = n.NpcId,
            Name = n.Name,
            CurrentRole = n.CurrentRole,
            AssignedJobId = n.AssignedJobId,
            Activity = n.CurrentActivity,
            CurrentGoal = n.CurrentGoal,
            Hunger = n.Needs.Hunger,
            Fatigue = n.Needs.Fatigue,
            Social = n.Needs.Social,
            Safety = n.Needs.Safety,
            JobSatisfaction = n.Needs.JobSatisfaction,
            Stress = n.Needs.Stress,
            Wellbeing = n.Needs.Wellbeing
        }).ToList();

        var relationships = state.Relationships.Select(r => new RelationshipSimulationSummary
        {
            FromNpcId = r.FromNpcId,
            ToNpcId = r.ToNpcId,
            Kind = r.Kind,
            Trust = r.Trust ?? 0,
            Affection = r.Affection ?? 0,
            Respect = r.Respect ?? 0,
            Resentment = r.Resentment ?? 0,
            Fear = r.Fear ?? 0,
            Familiarity = r.Familiarity ?? 0
        }).ToList();

        var spawners = project.SpawnSources.Select(sp =>
        {
            var ledger = state.SpawnLedgers.FirstOrDefault(l => l.SourceId == sp.Id);
            return new SpawnLedgerSummary
            {
                SpawnerId = sp.Id,
                Name = sp.Name,
                Kind = sp.Kind,
                Enabled = ledger?.Enabled ?? (sp.Enabled ?? true),
                ActiveCount = ledger?.ActiveActorIds.Count ?? 0,
                MaxAlive = sp.MaxAlive,
                TotalSpawned = ledger?.TotalSpawned ?? 0,
                TotalDeaths = ledger?.TotalDeaths ?? 0,
                LastStatusReason = ledger?.LastStatusReason ?? "unknown"
            };
        }).ToList();

        var rumors = state.NpcBeliefs.Select(b => $"{b.NpcId}: «{b.FactId}» = {b.BelievedValue} ({b.Confidence}%, {b.Channel})").ToList();

        return new DaySimulationReport
        {
            StartDay = startDay,
            StartHour = startHour,
            EndDay = world.WorldDay,
            EndHour = world.WorldHour,
            TotalTicks = ticksToRun,
            Events = events,
            Settlements = settlements,
            Npcs = npcs,
            Relationships = relationships,
            Spawners = spawners,
            RumorsKnown = rumors
        };
    }
}

public sealed record SettlementSimulationSummary
{
    public required string SettlementId { get; init; }
    public required string Name { get; init; }
    public required int TotalVacancies { get; init; }
    public required int FilledVacancies { get; init; }
    public required int OpenVacancies { get; init; }
    public string? NeededRole { get; init; }
    public required double Prosperity { get; init; }
    public required double FoodSupply { get; init; }
    public required double DefenseLevel { get; init; }
    public required double Morale { get; init; }
}

public sealed record NpcSimulationSummary
{
    public required string NpcId { get; init; }
    public required string Name { get; init; }
    public required string CurrentRole { get; init; }
    public string? AssignedJobId { get; init; }
    public required string Activity { get; init; }
    public required string CurrentGoal { get; init; }
    public required double Hunger { get; init; }
    public required double Fatigue { get; init; }
    public required double Social { get; init; }
    public required double Safety { get; init; }
    public required double JobSatisfaction { get; init; }
    public required double Stress { get; init; }
    public required double Wellbeing { get; init; }
}

public sealed record RelationshipSimulationSummary
{
    public required string FromNpcId { get; init; }
    public required string ToNpcId { get; init; }
    public required string Kind { get; init; }
    public long Trust { get; init; }
    public long Affection { get; init; }
    public long Respect { get; init; }
    public long Resentment { get; init; }
    public long Fear { get; init; }
    public long Familiarity { get; init; }
}

public sealed record SpawnLedgerSummary
{
    public required string SpawnerId { get; init; }
    public required string Name { get; init; }
    public required string Kind { get; init; }
    public required bool Enabled { get; init; }
    public required int ActiveCount { get; init; }
    public required long MaxAlive { get; init; }
    public required long TotalSpawned { get; init; }
    public required long TotalDeaths { get; init; }
    public required string LastStatusReason { get; init; }
}

public sealed record DaySimulationReport
{
    public required long StartDay { get; init; }
    public required long StartHour { get; init; }
    public required long EndDay { get; init; }
    public required long EndHour { get; init; }
    public required long TotalTicks { get; init; }
    public required List<string> Events { get; init; }
    public required List<SettlementSimulationSummary> Settlements { get; init; }
    public required List<NpcSimulationSummary> Npcs { get; init; }
    public required List<RelationshipSimulationSummary> Relationships { get; init; }
    public required List<SpawnLedgerSummary> Spawners { get; init; }
    public required List<string> RumorsKnown { get; init; }
}
