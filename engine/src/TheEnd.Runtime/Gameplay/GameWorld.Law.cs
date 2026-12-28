using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The guards and other people's goods. Only what a guard has seen counts: first a warning, after it they take the hero. Near death the hero is
/// asked: pay, go into custody, or fight on. A crash turns the heads of guards who saw nothing.
/// </summary>
public sealed partial class GameWorld
{
    /// <summary>How far a guard sees what one does, by day and by night, how wide, and how far a crash is heard; how far the call for help goes. Metres, degrees.</summary>
    public const double GuardSees = 15, GuardSeesAtNight = 9, GuardArcOfSight = 170, CrashHeard = 16, CallHeard = 25;
    /// <summary>How long a warning and a chase are remembered, seconds; how far from the post a guard follows.</summary>
    public const double WarnedFor = 180, WantedFor = 300, GuardLeash = 45;
    /// <summary>From this share of health the guards stop and ask.</summary>
    public const double AsksBelow = .1;
    public const long CustodyHours = 12;
    public const string LawTalk = "law";
    private long lawLevel, lawFine; private double lawLeft, lawGrace; private string? lawGuard; private bool lawRefused;

    private bool IsGuard(Actor actor) => actor.Id != PlayerId && actor.ArenaRunId is null && characters[actor.CharacterId] is { SocialRole: "guard" } who && TeamOf(who) != "hostile";
    /// <summary>A guard now after the hero.</summary>
    private bool Chases(Actor actor) => actor.Team == "hostile" && IsGuard(actor);
    private bool Witnesses(Actor guard)
    {
        var hero = Player; var far = Distance(guard, hero); if (!guard.Alive || far > (Night ? GuardSeesAtNight : GuardSees) || (guard.X < 0) != (hero.X < 0)) return false;
        var (dx, dz) = Direction(guard.X, guard.Z, hero.X, hero.Z); if (far > 1.5 && guard.FacingX * dx + guard.FacingZ * dz < Math.Cos(GuardArcOfSight * Math.PI / 360)) return false;
        // Barrels and benches hide nobody, houses and trunks do.
        for (double at = .25; at < far; at += .25) { double x = guard.X + dx * at, z = guard.Z + dz * at; if (MountainAt(x, z) || ObstaclesNear(x, z, 0).Any(o => (guard.Up <= 0 && hero.Up <= 0 || Stops(o, x, z, guard.Up + (hero.Up - guard.Up) * at / far + 1.6)) && !o.Low && !bodies.ContainsKey(o.PlacementId) && Inside(o, x, z, 0))) return false; }
        return true;
    }
    private void Heard(double x, double z)
    {
        foreach (var guard in actors) if (guard.Alive && guard.Action == "idle" && guard.Team != "hostile" && IsGuard(guard) && Distance(guard.X, guard.Z, x, z) <= CrashHeard) Face(guard, x, z);
    }
    private void Shout(Actor who, string text) { log.Add(new() { Tick = Tick, Kind = "shout", Text = text, X = who.X, Z = who.Z - who.Up, SourceId = who.Id }); TrimLog(); }

    /// <summary>The hero has done harm to somebody's goods, or to somebody.</summary>
    private void Offend(long fine, bool grave = false)
    {
        var hero = Player; if (hero.ArenaRunId is not null || lawGuard is not null) return;
        if (!grave) News("hero_smashed", hero.X, hero.Z, "hero", 14);
        var guard = actors.Where(a => IsGuard(a) && Witnesses(a)).MinBy(a => Distance(a, hero)); if (guard is null) return;
        lawFine += fine; if (lawGrace > 0 && !grave) return; // The swing that was on its way when they called.
        if (lawLevel == 2) { lawLeft = WantedFor; return; }
        Face(guard, hero.X, hero.Z);
        if (lawLevel == 0 && !grave)
        {
            lawLevel = 1; lawLeft = WarnedFor; lawGrace = 1.2; if (hero.Order == "smash") hero.Order = "none"; hero.Pressed = false;
            Shout(guard, "Эй! Не тронь чужое добро! Ещё раз — и возьмём тебя!"); return;
        }
        Shout(guard, grave ? "Ах ты разбойник! Стража, ко мне!" : "Тебя предупреждали! Взять его!"); Pursue();
    }
    private void Pursue()
    {
        lawLevel = 2; lawLeft = WantedFor;
        foreach (var guard in actors) if (guard.Alive && IsGuard(guard) && Distance(guard, Player) <= CallHeard) { guard.Team = "hostile"; guard.Mood = null; Realize(guard); }
    }
    private void StandDown(Actor guard)
    {
        guard.Team = TeamOf(characters[guard.CharacterId]); guard.LastTargetId = guard.LastAttackerId = null; guard.Engaged = false; guard.BackOff = guard.Wait = 0; guard.Notice = 0; guard.Aware = false; guard.GoesHome = true; guard.Way = null;
        if (guard.Action is "windup" or "guard") { guard.Action = "idle"; guard.ActionTime = 0; guard.Attack = null; guard.Held = guard.Heavy = false; }
    }
    private void ForgetLaw()
    {
        foreach (var guard in actors) if (guard.Alive && Chases(guard)) StandDown(guard);
        if (activeDialogue?.DialogueId == LawTalk) activeDialogue = null;
        var hero = Player; if (hero.Order == "attack") hero.Order = "none"; hero.HitIds.Clear();
        lawLevel = lawFine = 0; lawLeft = lawGrace = 0; lawGuard = null; lawRefused = false;
    }

    /// <summary>What a guard does about the hero. False when there is nothing, and it goes about its own business.</summary>
    private bool GuardBrain(Actor guard, CharacterDefinition character, double dt)
    {
        var hero = Player;
        if (guard.Team == "hostile")
        {
            if (lawLevel < 2) { StandDown(guard); return true; }
            if (lawGuard is not null) { if (guard.Action == "idle") Face(guard, hero.X, hero.Z); return true; }
            if (!hero.Alive || hero.ArenaRunId is not null || (guard.X < 0) != (hero.X < 0) || Distance(hero.X, hero.Z, guard.HomeX, guard.HomeZ) > GuardLeash) { StandDown(guard); return true; }
            Fight(guard, character, hero, dt); return true;
        }
        if (lawLevel == 2 && lawGuard is null && hero.Alive && Distance(hero.X, hero.Z, guard.HomeX, guard.HomeZ) <= GuardLeash && Witnesses(guard)) { Shout(guard, "Вот он! Держи!"); Pursue(); return true; }
        if (!guard.GoesHome || Defends(guard, dt) is not null) return false;
        if (Distance(guard.X, guard.Z, guard.HomeX, guard.HomeZ) > .3 && (guard.Action != "idle" || GoTo(guard, guard.HomeX, guard.HomeZ, dt))) return true;
        guard.GoesHome = false; guard.Hp = guard.MaxHp; guard.HeroDamage = 0; return true;
    }
    private void UpdateLaw(double dt)
    {
        if (lawGrace > 0) lawGrace -= dt; if (lawLevel == 0) return;
        if (lawGuard is not null)
        {
            // Walking away, striking or turning to somebody else is an answer too.
            if (Find(lawGuard) is not { Alive: true } guard || Distance(guard, Player) > 6 || Player.Action is "windup" or "active" || activeDialogue?.DialogueId != LawTalk) RefuseLaw();
            return;
        }
        if (!actors.Any(a => a.Alive && Chases(a)) && (lawLeft -= dt) <= 0) ForgetLaw();
    }
    /// <summary>Whether this blow of a guard would leave less than a tenth: then it is held back and the hero is asked.</summary>
    private bool AsksInstead(Actor attacker, Actor target, double damage) => target.Id == PlayerId && lawLevel == 2 && !lawRefused && Chases(attacker) && (lawGuard is not null || target.Hp - damage < target.MaxHp * AsksBelow);
    private void AskHero(Actor guard)
    {
        if (lawGuard is not null) return;
        var hero = Player; DropLoad(); lawGuard = guard.Id; hero.Order = "none"; hero.Pressed = hero.Held = false; if (hero.Action != "dead") { hero.Action = "idle"; hero.ActionTime = 0; hero.Attack = null; hero.CastSkillId = null; }
        foreach (var one in actors) if (one.Alive && Chases(one) && one.Action != "idle") { one.Action = "idle"; one.ActionTime = 0; one.Attack = null; one.Held = one.Heavy = false; one.CastSkillId = null; }
        lawFine += 50; var name = characters[guard.CharacterId].Name; var text = $"Хватит! Ты едва на ногах стоишь. Плати {lawFine} золотых за всё, что натворил, или пойдёшь под стражу."; talkNear = false;
        activeDialogue = new()
        {
            DialogueId = LawTalk, NodeId = "ask", NpcId = guard.CharacterId, SpeakerId = guard.CharacterId, SpeakerName = name, Participants = [guard.CharacterId], PortraitAssetId = characters[guard.CharacterId].AssetId, Text = text,
            Choices = [new() { Id = "pay", Text = $"Заплатить штраф: {lawFine} золотых", Available = Gold >= lawFine, LockedReason = Gold >= lawFine ? null : $"у вас только {Gold}" },
                new() { Id = "custody", Text = $"Сдаться и пойти под стражу ({CustodyHours} часов)", Available = true }, new() { Id = "refuse", Text = "Не дождётесь! (бой продолжится)", Available = true }]
        };
        Event("dialogue", $"{name}: {text}");
    }
    private void AnswerLaw(string choice)
    {
        if (lawGuard is null) { activeDialogue = null; return; }
        if (choice == "refuse") { RefuseLaw(); return; }
        if (choice == "pay" && Gold < lawFine || choice is not ("pay" or "custody")) return;
        var hero = Player; CombatMode = false;
        if (choice == "pay") { var paid = lawFine; Gold -= paid; Event("item", $"Штраф уплачен: {paid} золота. Стража вас отпустила."); ForgetLaw(); return; }
        ForgetLaw(); hourOffsetTicks += CustodyHours * TicksPerHour; UpdateNpcSchedules(forceImmediate: true); UpdateSpawnSources(initial: false);
        foreach (var guard in actors) if (guard.GoesHome && guard.Alive) { (guard.X, guard.Z) = (guard.HomeX, guard.HomeZ); guard.GoesHome = false; guard.Hp = guard.MaxHp; guard.HeroDamage = 0; }
        (hero.X, hero.Z) = (spawnX, spawnZ); hero.PushX = hero.PushZ = 0; hero.Way = null; hero.Hp = Math.Max(hero.Hp, hero.MaxHp * .5); Stamina = MaxStamina;
        Event("jail", $"Вы отсидели под стражей {CustodyHours} часов. Вас отпустили.");
    }
    private void RefuseLaw() { lawGuard = null; lawRefused = true; lawLeft = WantedFor; if (activeDialogue?.DialogueId == LawTalk) activeDialogue = null; }

    private LawState? LawNow() => lawLevel == 0 && lawFine == 0 ? null : new() { Level = lawLevel, Fine = lawFine, Left = Math.Max(0, lawLeft), GuardId = lawGuard, Refused = lawRefused ? true : null };
    private void RestoreLaw(GameWorldState state)
    {
        if (state.Law is { } law) (lawLevel, lawFine, lawLeft, lawGuard, lawRefused) = (law.Level, law.Fine, law.Left, law.GuardId, law.Refused == true);
        // A guard caught on the way home when the game was saved finds the way after it too.
        foreach (var guard in actors) if (guard.Alive && (IsGuard(guard) || IsCarpenter(guard)) && guard.Team != "hostile" && Distance(guard.X, guard.Z, guard.HomeX, guard.HomeZ) > .3 && (ResolveNpcState(guard.Id) is not { } npc || GetScheduleFor(npc).Count == 0)) guard.GoesHome = true;
    }
}
