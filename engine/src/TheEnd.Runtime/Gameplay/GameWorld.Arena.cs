using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Fights in a ring. An arena is a list of fighters who come one lot after another; those marked as coming together with the lot before them make a mixed
/// company. An arena stands on the map by a placement linked to it. When it has a master, the fights are arranged by talking to them: they offer every
/// fight they are the master of, all of them held in the one ring; they bind the hero's wounds before a fight and stop it before the last blow.
/// </summary>
public sealed partial class GameWorld
{
    public const string ArenaTalk = "arena"; private const string FightChoice = "fight_", GroupChoice = "group_";

    // ---------- The master ----------
    private HashSet<string>? masters;
    /// <summary>The master of an arena stays by it: no rounds of the village, no thieves to look for.</summary>
    private bool HoldsFights(string characterId) => (masters ??= [.. project.Arenas.Select(a => a.MasterId).OfType<string>()]).Contains(characterId);
    private List<ArenaDefinition> FightsOf(string characterId) => [.. project.Arenas.Where(a => a.MasterId == characterId)];
    /// <summary>Where a fight is held: at its own place, else at that of any other fight of the same master.</summary>
    private WorldPlacement? RingOf(ArenaDefinition fight)
    {
        WorldPlacement? shared = null;
        foreach (var placed in placements.Values)
        {
            if (placed.Placement.Kind == "npc" || arenaOf(placed) is not { } definition) continue; if (definition.Id == fight.Id) return placed.Placement;
            if (fight.MasterId is not null && definition.MasterId == fight.MasterId) shared ??= placed.Placement;
        }
        return shared;
    }
    /// <summary>The master of an arena says which fights there are. False for anybody else.</summary>
    private bool OfferFights(Actor npc, string? group = null)
    {
        var fights = FightsOf(npc.CharacterId); if (fights.Count == 0) return false; var who = characters[npc.CharacterId]; Face(npc, Player.X, Player.Z);
        var groups = fights.Select(f => f.Group).OfType<string>().Distinct().ToList(); var choices = new List<ActiveDialogueChoiceView>(); string text;
        void Offer(ArenaDefinition fight)
        {
            var level = fight.Waves.Max(w => characters[w.CharacterId].Level ?? 1);
            choices.Add(new() { Id = FightChoice + fight.Id, Text = $"{fight.Name} · {level} уровень" + (fight.RewardGold > 0 ? $" · {fight.RewardGold} золота" : ""), Available = true });
        }
        if (arena is not null) { text = "Бой ещё идёт. Сначала закончите его."; }
        else if (group is null)
        {
            text = "Хочешь на песок? Выбирай бой. Раны перевяжу, а до смерти драться не дам.";
            for (var i = 0; i < groups.Count; i++) choices.Add(new() { Id = GroupChoice + i, Text = groups[i], Available = true }); foreach (var fight in fights.Where(f => f.Group is null)) Offer(fight);
        }
        else { text = $"{group}. С кем?"; foreach (var fight in fights.Where(f => f.Group == group)) Offer(fight); choices.Add(new() { Id = "back", Text = "Другой бой", Available = true }); }
        choices.Add(new() { Id = "no", Text = "Не сейчас", Available = true });
        activeDialogue = new() { DialogueId = ArenaTalk, NodeId = group is null ? "ask" : GroupChoice + groups.IndexOf(group), NpcId = npc.CharacterId, SpeakerId = npc.CharacterId, SpeakerName = who.Name, Participants = [npc.CharacterId], PortraitAssetId = who.AssetId, Text = text, Choices = choices };
        Event("dialogue", $"{who.Name}: {text}"); return true;
    }
    private void AnswerFight(string choice)
    {
        var master = activeDialogue!.NpcId; activeDialogue = null; var npc = actors.Where(a => a.CharacterId == master && a.Alive).OrderBy(a => Distance(a, Player)).FirstOrDefault(); if (npc is null) return;
        if (choice == "back") { OfferFights(npc); return; }
        if (choice.StartsWith(GroupChoice, StringComparison.Ordinal) && int.TryParse(choice[GroupChoice.Length..], out var at) && FightsOf(master).Select(f => f.Group).OfType<string>().Distinct().ElementAtOrDefault(at) is { } group) { OfferFights(npc, group); return; }
        if (!choice.StartsWith(FightChoice, StringComparison.Ordinal) || FightsOf(master).Find(f => f.Id == choice[FightChoice.Length..]) is not { } fight) return;
        if (Distance(npc, Player) > InteractDistance + 2) { Event("error", "Подойдите к распорядителю."); return; }
        if (RingOf(fight) is not { } ring) { Event("error", "Арены нет на карте."); return; }
        StartArena(ring, fight);
    }
    /// <summary>Beaten in a ring that has a master: the fight is stopped, the hero stands beside the master again. Nothing else is lost or forgiven.</summary>
    private bool Spared()
    {
        if (arena is not { } run || arenas[run.ArenaId].MasterId is not { } master) return false; var hero = Player;
        Event("arena", $"{characters[master].Name}: Стой! Бой окончен. Отдышись и приходи ещё."); EndArena(); DropLoad(); StandUp();
        hero.Action = "idle"; hero.ActionTime = 0; hero.Hp = hero.MaxHp; Stamina = MaxStamina; winded = false; (hero.X, hero.Z) = (run.ReturnX, run.ReturnZ); hero.PushX = hero.PushZ = 0; hero.Order = "none"; hero.Way = null; hero.CastSkillId = null; hero.Attack = null; hero.Held = hero.Heavy = hero.HasBlade = false;
        return true;
    }

    // ---------- The fight ----------
    private void StartArena(WorldPlacement placement, ArenaDefinition definition)
    {
        if (arena is not null) { Event("error", "Бой на арене уже идёт."); return; }
        if (summoner is not null) { Event("error", "К вам идёт стражник: сначала поговорите с ним."); return; }
        if (lawLevel == 2) { Event("error", $"Вас ищет стража, на арену не пустят. Уберите оружие (Z) и щёлкните по стражнику — или переждите: ещё {LawWords.Left(lawLeft)}."); return; }
        foreach (var dead in actors.Where(a => a.ArenaRunId is not null && a.Id != PlayerId && !a.Alive).ToList()) RemoveActor(dead);
        var player = Player;
        arena = new() { Id = "arena-run-" + (++serial), ArenaId = definition.Id, PlacementId = placement.Id, Wave = 0, CenterX = placement.X, CenterZ = placement.Z,
            Radius = definition.Radius, ReturnX = player.X, ReturnZ = player.Z, NextWaveIn = 0 };
        // Enter the ring on the near side so the fight starts inside its border.
        var (dx, dz) = Direction(placement.X, placement.Z, player.X, player.Z);
        player.X = placement.X + dx * definition.Radius * .5; player.Z = placement.Z + dz * definition.Radius * .5;
        if (!CanStand(player, player.X, player.Z)) { player.X = placement.X; player.Z = placement.Z; }
        player.ArenaRunId = arena.Id; player.Order = "none"; player.Way = null; CombatMode = true;
        if (definition.MasterId is not null) { player.Hp = player.MaxHp; Stamina = MaxStamina; winded = false; }
        var lots = definition.Waves.Where((w, i) => i == 0 || w.Together != true).Count();
        Event("arena", $"Арена «{definition.Name}»: бой начался!" + (lots > 1 || definition.MasterId is null ? $" Волн: {lots}." : ""));
        SpawnWave(definition, 0);
    }
    /// <summary>Lets in the lot that begins with this wave and everybody who comes together with it.</summary>
    private void SpawnWave(ArenaDefinition definition, int wave)
    {
        var last = wave; while (last + 1 < definition.Waves.Count && definition.Waves[last + 1].Together == true) last++;
        var run = arena = arena! with { Wave = last, NextWaveIn = 0 }; var player = Player;
        var lot = definition.Waves.Skip(wave).Take(last - wave + 1).SelectMany(w => Enumerable.Repeat(characters[w.CharacterId], (int)w.Count)).ToList(); var count = lot.Count;
        var baseAngle = Math.Atan2(player.Z - run.CenterZ, player.X - run.CenterX) + Math.PI;
        for (var i = 0; i < count; i++)
        {
            var character = lot[i]; var angle = baseAngle + (i - (count - 1) / 2.0) * Math.Min(.6, Math.PI * 1.4 / Math.Max(1, count));
            var x = Math.Clamp(run.CenterX + Math.Cos(angle) * run.Radius * .6, 0, Width); var z = Math.Clamp(run.CenterZ + Math.Sin(angle) * run.Radius * .6, 0, Depth);
            AddActor(new Actor { Id = $"{run.Id}-w{wave}-{i}", CharacterId = character.Id, Team = "hostile", X = x, Z = z, HomeX = x, HomeZ = z,
                Hp = MaxHpOf(character), MaxHp = MaxHpOf(character), ArenaRunId = run.Id, FacingX = -Math.Cos(angle), FacingZ = -Math.Sin(angle) });
        }
        var number = 1 + definition.Waves.Take(wave).Where((w, i) => i > 0 && w.Together != true).Count() + (wave > 0 ? 1 : 0); var all = definition.Waves.Where((w, i) => i == 0 || w.Together != true).Count();
        var names = string.Join(", ", lot.GroupBy(c => c.Name).Select(g => $"{g.Key} × {g.Count()}")); Event("arena", all > 1 ? $"Волна {number}/{all}: {names}." : $"Против вас: {names}.");
    }
    private void UpdateArena(double dt)
    {
        if (arena is not { } run) return;
        var definition = arenas[run.ArenaId];
        if (actors.Any(a => a.ArenaRunId == run.Id && a.Id != PlayerId && a.Alive)) return;
        if (run.Wave + 1 < definition.Waves.Count)
        {
            if (run.NextWaveIn <= 0) { arena = run with { NextWaveIn = 2 }; Event("arena", "Волна отбита! Следующая через 2 секунды."); return; }
            var left = run.NextWaveIn - dt;
            if (left > 0) { arena = run with { NextWaveIn = left }; return; }
            SpawnWave(definition, (int)run.Wave + 1); return;
        }
        // An arena can be fought again and again, so it teaches as its strongest fighter does.
        var levels = definition.Waves.Select(w => characters[w.CharacterId].Level).ToList();
        var learned = (long)Math.Round(definition.RewardXp * HeroRules.XpFactor(Level, levels.Max(l => l ?? 1)), MidpointRounding.AwayFromZero);
        Gold += definition.RewardGold;
        Event("arena", $"Победа на арене «{definition.Name}»! +{definition.RewardGold} золота" + (learned > 0 ? $", +{learned} опыта." : ".")); GainXp(learned);
        foreach (var item in definition.RewardItemIds) AddItem(item);
        EndArena();
        QuestEvent("winArena", definition.Id);
    }
    private void EndArena()
    {
        if (arena is not { } run) return;
        // The fallen stay on the sand; only fighters still standing leave with the arena.
        foreach (var standing in actors.Where(a => a.ArenaRunId == run.Id && a.Id != PlayerId && a.Alive).ToList()) RemoveActor(standing);
        Player.ArenaRunId = null; arena = null;
        // The fight is over: the weapon goes away by itself.
        CombatMode = false; aimedPeaceful = null; Player.Pressed = Player.GuardQueued = false; if (Player.Order is "attack" or "smash") Player.Order = "none"; if (Player.Action == "guard") { Player.Action = "idle"; Player.ActionTime = 0; }
    }

    // ---------- What an enemy has on ----------
    /// <summary>A thing somebody but the hero has on, by its place on the body.</summary>
    private ItemDefinition? WornBy(Actor actor, string slot)
    {
        foreach (var id in characters[actor.CharacterId].WornItemIds) if (items.TryGetValue(id, out var item) && EquipmentSlots.Of(item) == slot) return item;
        return null;
    }
    /// <summary>A blow with a shield needs a shield: an enemy without one does not try it.</summary>
    private bool HasFor(Actor actor, SkillDefinition skill) => skill.Shape == Slam ? SkillRules.Lacks(skill, Held(characters[actor.CharacterId].WeaponItemId), WornBy(actor, EquipmentSlots.OffHand)) is null : skill.Shape != SkillRules.Bash || HasShield(actor);
    /// <summary>From how far an enemy tries a skill: a whirl and a double blow from where its weapon reaches, a shield from where it meets a body.</summary>
    private double SkillReach(Actor actor, Actor target, SkillDefinition skill) => skill.Shape switch
    {
        SkillBlow.Spin or SkillBlow.Double => Math.Max(skill.Range, Reach(actor) + BodyRadius(target) - ActorRadius * .5), SkillRules.Bash => skill.Range + ActorRadius, Slam => skill.Radius * .8,
        "area" => skill.Range + skill.Radius * .5, _ => skill.Range
    };
    /// <summary>The weapon already reaches, the shield does not yet: with its blow ready an enemy comes that step nearer.</summary>
    private bool StepsInToBash(Actor actor, CharacterDefinition character, Actor target) => character.SkillIds.Any(id => skills.TryGetValue(id, out var s) && s.Shape == SkillRules.Bash && HasFor(actor, s) && actor.Cooldowns.GetValueOrDefault(id) <= 0
        && Distance(actor, target) > SkillReach(actor, target, s));
}
