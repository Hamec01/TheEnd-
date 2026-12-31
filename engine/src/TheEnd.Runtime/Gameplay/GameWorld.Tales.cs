using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// What a told story needs of the world: someone who walks with the hero, words said over heads while life goes on, people who live now here and now
/// there, and one who comes for the hero by themself. All of it is given by the author's data; no story is named here.
/// </summary>
public sealed partial class GameWorld
{
    /// <summary>How near a companion keeps, how far one who is offended; from where they no longer run after the hero but call and wait, and from where they come on again. Metres.</summary>
    public const double KeepsNear = 1.9, KeepsAside = 5, CallsFrom = 24, ComesAgain = 13;
    /// <summary>So long they wait for a hero who has gone away, seconds of play (six hours of the world).</summary>
    public const double WaitsForHero = 180;
    /// <summary>An enemy this near makes a companion hide behind the hero, and a story fall silent. Metres.</summary>
    public const double DangerNear = 13;
    /// <summary>People change their place only out of the hero's sight, metres.</summary>
    public const double OutOfSight = 42;
    /// <summary>One who hunts the hero: how far off they come into view, from where they speak, and from where they lose the hero and find them again. Metres.</summary>
    public const double HunterComes = 30, HunterSpeaks = 5, HunterLoses = 48, HunterFinds = 14;
    private const double HearsScene = 26;
    private static readonly string[] WaitWords = ["Эй! Не беги так! Я за тобой не поспеваю!", "Ты где там? Я тут стою!", "Вернись! Одна я не пойду!", "Долго мне ещё ждать?"];

    private CompanionState? companion; private SceneState? scene; private readonly List<HunterState> hunters = [];
    private (string Scene, long Line)? timedSceneLine;
    private readonly Dictionary<string, long> flagTimes = new(StringComparer.Ordinal);
    private Dictionary<string, SceneDefinition>? scenesById;
    private Dictionary<string, SceneDefinition> ScenesById => scenesById ??= project.Scenes.ToDictionary(s => s.Id, StringComparer.Ordinal);

    private Actor? ActorOf(string characterId) => actors.Find(a => a.Id != PlayerId && a.CharacterId == characterId && !IsCorpse(a));
    private bool IsCompanion(Actor actor) => companion?.ActorId == actor.Id;
    private HunterState? HunterOf(Actor actor) => hunters.Count == 0 ? null : hunters.Find(h => h.ActorId == actor.Id);
    /// <summary>Such a one does not go about the day's affairs.</summary>
    private bool InTale(Actor actor) => IsCompanion(actor) || hail?.Who == actor || host?.Who == actor || HunterOf(actor) is { Stage: not "lost" };
    private bool SamePlace(Actor a, Actor b) => (a.X < 0) == (b.X < 0) && (a.X >= 0 || RoomAt(a.X, a.Z)?.Id == RoomAt(b.X, b.Z)?.Id);
    private Actor? DangerTo(Actor one) => actors.Where(a => a.Alive && a.Team == "hostile" && a.ArenaRunId is null && Distance(a, one) <= DangerNear && !(KindOf(a) is { } kind && Beasts.LifeOf(kind).Timid)).MinBy(a => Distance(a, one));

    private void UpdateTales(double dt)
    {
        // Every mark remembers when it was made: stories go on by the time that has passed.
        if (flagTimes.Count > 0 || flags.Count > 0)
        {
            foreach (var flag in flags) flagTimes.TryAdd(flag, Clock);
            if (flagTimes.Count > flags.Count) foreach (var gone in flagTimes.Keys.Where(k => !flags.Contains(k)).ToList()) flagTimes.Remove(gone);
        }
        KeepCompanion(dt); KeepScene(dt); KeepHail(dt); KeepHost(dt); KeepHunters(); if (Tick % 15 == 0) { KeepPresence(false); KeepEscort(); }
        foreach (var actor in actors) if (actor.GestureFor > 0 && (actor.GestureFor -= dt) <= 0) actor.Gesture = null;
    }
    private bool? TaleCondition(QuestCondition c) => c.Type switch
    {
        "flagOlder" => flags.Contains(c.TargetId ?? "") && Clock - flagTimes.GetValueOrDefault(c.TargetId ?? "", Clock) >= (c.Value ?? 0) * TicksPerHour,
        "flagNotOlder" => !(flags.Contains(c.TargetId ?? "") && Clock - flagTimes.GetValueOrDefault(c.TargetId ?? "", Clock) >= (c.Value ?? 0) * TicksPerHour),
        "heroNotTalking" => activeDialogue is null,
        "bookRead" => readBooks.Contains(c.TargetId ?? ""),
        "heroNear" => ActorOf(c.TargetId ?? "") is { Alive: true } one && SamePlace(one, Player) && Distance(one, Player) <= (c.Value ?? 6),
        "heroInRoom" => Player.X < 0 && RoomAt(Player.X, Player.Z)?.Id == c.TargetId,
        _ => null
    };
    private bool TaleEffect(QuestEffect effect)
    {
        switch (effect.Type)
        {
            case "follow_hero":
                if (ActorOf(effect.TargetId) is not { Alive: true } one) return true;
                if (companion is { } had && had.ActorId != one.Id) LeaveHero();
                companion = new() { ActorId = one.Id, LostFlag = effect.SecondaryId, Aside = effect.Value == "aside" ? true : null }; one.Team = "ally"; one.Work = null; one.JobId = null; return true;
            case "stop_following": if (companion is not null) LeaveHero(); return true;
            case "play_scene": if (ScenesById.ContainsKey(effect.TargetId)) scene = new() { SceneId = effect.TargetId, Line = 0, Rest = 0 }; return true;
            case "stop_scene": if (effect.TargetId.Length == 0 || scene?.SceneId == effect.TargetId) scene = null; return true;
            case "hunt_hero":
                if (ActorOf(effect.TargetId) is not { Alive: true } hunter) return true;
                hunters.RemoveAll(h => h.ActorId == hunter.Id); hunters.Add(new() { ActorId = hunter.Id, SceneId = string.IsNullOrEmpty(effect.SecondaryId) ? null : effect.SecondaryId, Stage = "seek" }); return true;
            case "teach_skill": Teach(effect.TargetId); return true;
            case "teach_craft": TeachCraft(effect.TargetId, effect.Amount ?? 0); return true;
            case "call_guards": CallGuards(effect.Amount ?? 200); return true;
        }
        return false;
    }

    // ---------- The one who walks with the hero ----------
    private void LeaveHero()
    {
        if (companion is null) return;
        if (Find(companion.ActorId) is { Alive: true } one) { one.Team = TeamOf(characters[one.CharacterId]); one.Way = null; if (Homes.TryGetValue(one.Id, out var places) && PlaceNow(places) is { } place) (one.HomeX, one.HomeZ) = (place.X, place.Z); else (one.HomeX, one.HomeZ) = (one.X, one.Z); }
        companion = null;
    }
    private void KeepCompanion(double dt)
    {
        if (companion is not { } with) return; var hero = Player;
        if (Find(with.ActorId) is not { Alive: true } one) { companion = null; return; }
        if (!hero.Alive) return;
        var far = SamePlace(one, hero) ? Distance(one, hero) : double.MaxValue; var lost = with.LostFor ?? 0;
        if (lost > 0 ? far > ComesAgain : far > CallsFrom)
        {
            // A fight near by is not going away.
            if (DangerTo(hero) is not null && far < CallsFrom * 2) return;
            var called = with.Called ?? 0; if (lost >= called * 12 && called < WaitWords.Length && (one.X < 0) == (hero.X < 0)) { Shout(one, WaitWords[called]); called++; }
            companion = with = with with { LostFor = lost + dt, Called = called };
            if (with.LostFor < WaitsForHero) return;
            var flag = with.LostFlag; if (scene is not null) scene = null; LeaveHero(); if (!string.IsNullOrEmpty(flag)) flags.Add(flag);
        }
        else if (lost > 0) companion = with with { LostFor = null, Called = null };
    }
    private void CompanionBrain(Actor one, double dt)
    {
        one.Work = null; one.Scared = false; one.LastTargetId = null; if (one.Action != "idle") return; var hero = Player;
        if (!SamePlace(one, hero))
        {
            // Through the door after the hero, or out of it after them.
            if (one.X < 0) { var way = DoorsById.Values.FirstOrDefault(d => d.RoomId == RoomAt(one.X, one.Z)?.Id); if (way is not null) { var (x, z) = StepOf(way); Put(one, x, z); } else Put(one, hero.X, hero.Z); return; }
            if (hero.X >= 0 || enteredDoorId is null || !DoorsById.TryGetValue(enteredDoorId, out var door)) return;
            var step = StepOf(door); if (Distance(one.X, one.Z, step.X, step.Z) <= 1.2 || !GoTo(one, step.X, step.Z, dt * 1.4)) Put(one, hero.X, hero.Z); return;
        }
        var far = Distance(one, hero); if ((companion!.LostFor ?? 0) > 0) { Face(one, hero.X, hero.Z); return; }
        if (DangerTo(hero) is { } foe)
        {
            var (ax, az) = Direction(foe.X, foe.Z, hero.X, hero.Z); double bx = hero.X + ax * 2.2, bz = hero.Z + az * 2.2;
            if (Distance(one.X, one.Z, bx, bz) > .7) GoTo(one, bx, bz, dt * 1.5); else Face(one, foe.X, foe.Z); return;
        }
        if (activeDialogue is not null && activeDialogue.NpcId is { } spoken && (spoken == one.Id || spoken == one.CharacterId)) { Face(one, hero.X, hero.Z); return; }
        var keeps = companion.Aside == true ? KeepsAside : KeepsNear; if (far <= keeps + (one.Moving ? 0 : .7)) { if (!hero.Moving) Face(one, hero.X, hero.Z); return; }
        GoTo(one, hero.X, hero.Z, dt * (far > keeps + 5 ? 1.7 : far > keeps + 2 ? 1.35 : 1));
    }
    /// <summary>Through a door with the hero, when they were at their side.</summary>
    private void BringCompanion(double x, double z)
    {
        if (companion is { } with && Find(with.ActorId) is { Alive: true } one && (with.LostFor ?? 0) <= 0 && Distance(one.X, one.Z, x, z) <= CallsFrom) Put(one, Player.X, Player.Z);
    }
    /// <summary>Sets somebody down at a place, or at the nearest free one.</summary>
    private void Put(Actor one, double x, double z)
    {
        one.Way = null; one.Up = 0; one.PushX = one.PushZ = 0; var (fromX, fromZ) = (one.X, one.Z); one.X = x; one.Z = z;
        for (var r = .9; r <= 6; r += .5)
            for (var i = 0; i < 10; i++) { double ax = x + Math.Cos(i * Math.Tau / 10) * r, az = z + Math.Sin(i * Math.Tau / 10) * r; if (CanStand(one, ax, az)) { (one.X, one.Z) = (ax, az); return; } }
        if (!CanStand(one, x, z)) (one.X, one.Z) = (fromX, fromZ);
    }
    private void KeepEscort()
    {
        if (companion is not { } with || Find(with.ActorId) is not { Alive: true } one) return;
        foreach (var quest in questDefinitions)
            if (quests.TryGetValue(quest.Id, out var state) && state.Status == "active" && StepOf(quest, state) is { } step)
                foreach (var goal in step.Objectives)
                    if (goal.Type == "escort" && goal.TargetId == one.CharacterId && goal.TargetX is { } x && goal.TargetZ is { } z && !state.Done.Contains(goal.Id)
                        && Distance(Player.X, Player.Z, x, z) <= (goal.SearchRadius ?? 8) && Distance(one.X, one.Z, x, z) <= (goal.SearchRadius ?? 8) + 4) { QuestEvent("escort", one.CharacterId); return; }
    }

    // ---------- One who has a task calls the hero over ----------
    private sealed record Hail(QuestDefinition Quest, Actor Who) { public double For; public bool Talks, Came; }
    private Hail? hail; private List<QuestDefinition>? hailing;
    /// <summary>From how far they call out, how near they come, after how long they give up; and having come, from how far they let the hero go.</summary>
    public const double HailsFrom = 13, HailTalks = 2.1; private const double HailGivesUp = 25, HailAgainHours = 3, HailLetsGo = 6;
    /// <summary>Said over the head by one who has come up. The conversation itself is the player's to begin, with a click.</summary>
    private static readonly string[] CameWords = ["Можно тебя на пару слов?", "Выслушаешь меня?", "Удели минутку, а?"];
    private void KeepHail(double dt)
    {
        hailing ??= [.. questDefinitions.Where(q => !string.IsNullOrEmpty(q.HailText) && !string.IsNullOrEmpty(q.GiverCharacterId))]; if (hailing.Count == 0) return;
        string Called(QuestDefinition q) => "hailed_" + q.Id; string Heard(QuestDefinition q) => "heard_" + q.Id;
        // Spoken with once, by whoever began it: the hero is not called again.
        if (activeDialogue is { } talk) foreach (var quest in hailing) if (Talker(talk.NpcId)?.CharacterId == quest.GiverCharacterId) { flags.Add(Heard(quest)); if (hail?.Quest == quest) hail.Talks = true; }
        var free = Player.Alive && activeDialogue is null && scene is null && !CombatMode && Player.ArenaRunId is null && hunters.Count == 0 && DangerTo(Player) is null;
        if (hail is { } now)
        {
            // While they talk the caller stands; then goes about their own business.
            if (now.Talks) { if (activeDialogue is null) hail = null; return; }
            now.For += dt; var far = SamePlace(now.Who, Player) ? Distance(now.Who, Player) : double.MaxValue;
            if (!now.Who.Alive || !free || far > HailsFrom * 1.8 || now.For > HailGivesUp || !Offers(now.Quest)) { now.Who.Way = null; hail = null; return; }
            if (now.Came) { if (far > HailLetsGo && Player.OrderTargetId != now.Who.Id) hail = null; return; }
            if (far > HailTalks || now.For <= 1 || hop is not null) return;
            now.Who.Way = null; Face(now.Who, Player.X, Player.Z);
            // Only a guard speaks to the hero without being asked.
            if (characters[now.Who.CharacterId].SocialRole == "guard") { if (Player.Order == "move") Player.Order = "none"; Talk(characters[now.Who.CharacterId]); if (activeDialogue is null) hail = null; else { now.Talks = true; flags.Add(Heard(now.Quest)); } return; }
            now.Came = true; now.For = 0; Speak(now.Who, CameWords[now.Who.CharacterId.Length % CameWords.Length]);
            return;
        }
        if (!free || Tick % 10 != 0) return;
        foreach (var quest in hailing)
        {
            if (flags.Contains(Heard(quest)) || flags.Contains(Called(quest)) && Clock - flagTimes.GetValueOrDefault(Called(quest), Clock) < HailAgainHours * TicksPerHour || !Offers(quest)) continue;
            if (ActorOf(quest.GiverCharacterId!) is not { Alive: true, Action: "idle", Scared: false } one || one.Team == "hostile" || InTale(one) || !SamePlace(one, Player) || Distance(one, Player) > HailsFrom) continue;
            flags.Add(Called(quest)); flagTimes[Called(quest)] = Clock; Face(one, Player.X, Player.Z); Shout(one, quest.HailText!); one.Gesture = "command_signal"; one.GestureFor = 1.2; one.Work = null; hail = new(quest, one); return;
        }
    }
    private bool Offers(QuestDefinition quest) => (!quests.TryGetValue(quest.Id, out var state) || state.Status == "offered") && CanStart(quest);
    private void HailBrain(Actor one, double dt)
    {
        one.Work = null; if (one.Action != "idle") return;
        if (hail!.For < 1 || hail.Came || Distance(one, Player) <= HailTalks) Face(one, Player.X, Player.Z); else GoTo(one, Player.X, Player.Z, dt * (Distance(one, Player) > 5 ? 1.35 : 1));
    }

    // ---------- Words over heads ----------
    private void KeepScene(double dt)
    {
        if (scene is not { } now) return;
        if (!ScenesById.TryGetValue(now.SceneId, out var told)) { scene = null; return; }
        // A loaded game restarts its current audio line: leave enough time to hear it completely.
        // The same minimum also keeps text changes from cutting through a recorded sentence.
        if (timedSceneLine != (now.SceneId, now.Line))
        {
            timedSceneLine = (now.SceneId, now.Line);
            if (now.Line > 0) { now = now with { Rest = Math.Max(now.Rest, SceneAudio.Default.MinimumSeconds(told, (int)now.Line - 1)) }; scene = now; }
        }
        var rest = Math.Max(0, now.Rest - dt); var hero = Player;
        var ending = now.Line >= told.Lines.Count;
        var line = told.Lines[(int)Math.Min(now.Line, told.Lines.Count - 1)]; var speaker = string.IsNullOrEmpty(line.SpeakerCharacterId) ? null : line.SpeakerCharacterId == Player.CharacterId ? hero : ActorOf(line.SpeakerCharacterId);
        if (speaker is { Alive: false }) { scene = null; return; } // The dead tell no more.
        // In a fight, in a talk, far from the hero: silent, and on from the same place later.
        var held = !hero.Alive || activeDialogue is not null || DangerTo(hero) is not null || speaker is not null && (!SamePlace(speaker, hero) || Distance(speaker, hero) > HearsScene) || IsCompanionLost();
        if (held) { if (now.Paused != true) scene = now with { Paused = true }; return; }
        if (ending) { if (rest > 0) { scene = now with { Rest = rest, Paused = null }; return; } scene = null; ApplyEffects(told.EndEffects, told.Id, "end"); return; }
        if (rest > 0) { scene = now with { Rest = rest, Paused = null }; return; }
        if (line.Within is { } within && told.TowardsX is { } tx && told.TowardsZ is { } tz && Distance(hero.X, hero.Z, tx, tz) > within) { scene = now with { Rest = 0, Paused = null }; return; }
        if (told.Staged == true)
        {
            // Everyone looks at the one who speaks; the words are read in the talk, not over the head, so there is time to read them.
            var reads = Math.Max(line.Pause ?? 0, 2.2 + line.Text.Length / 13.0); if (now.Line == 0) { Player.Order = "none"; conversations.Clear(); }
            Event("dialogue", speaker is null ? line.Text : $"{NameIn(speaker)}: {line.Text}");
            if (speaker is not null && speaker != hero && (line.Motion is not null || speaker.Pose is null)) { speaker.Gesture = line.Motion ?? "talk"; speaker.GestureFor = Math.Min(reads, line.Motion is null ? reads : 3.2); }
            if (speaker is not null) foreach (var one in actors) if (one != speaker && one.Alive && one.Pose is null && !one.Moving && SamePlace(one, speaker) && Distance(one, speaker) < HearsScene) Face(one, speaker.X, speaker.Z);
            scene = now with { Line = now.Line + 1, Rest = reads, Paused = null }; return;
        }
        var lasts = Math.Max(line.Pause ?? 1.6 + line.Text.Length / 20.0, SceneAudio.Default.MinimumSeconds(told, (int)now.Line));
        if (speaker is null) Event("dialogue", line.Text); else { if (line.Loud == true) Shout(speaker, line.Text); else Speak(speaker, line.Text); if (speaker != hero) { speaker.Gesture = line.Motion ?? (speaker.Moving ? null : "talk"); speaker.GestureFor = Math.Max(1, lasts - .3); } }
        scene = now with { Line = now.Line + 1, Rest = lasts, Paused = null };
    }
    /// <summary>A scene told as a talk: whose dialogue ID begins so is no dialogue of the author's, and it is never saved as one.</summary>
    public const string SceneTalk = "scene-talk-"; public const string SkipScene = "skip_scene";
    /// <summary>The staged scene the hero is watching now; the hero stands and listens until it ends or is skipped.</summary>
    private SceneDefinition? OnStage => scene is { Paused: not true, Line: > 0 } now && activeDialogue is null && ScenesById.TryGetValue(now.SceneId, out var told) && told.Staged == true && now.Line <= told.Lines.Count ? told : null;
    private string NameIn(Actor one) => ResolveNpcState(one.Id)?.Name ?? characters[one.CharacterId].Name;
    /// <summary>The line said now, as the talk along the bottom of the screen shows it.</summary>
    private ActiveDialogueState? StageTalk()
    {
        if (OnStage is not { } told) return null; var at = (int)scene!.Line - 1; var line = told.Lines[at]; var who = string.IsNullOrEmpty(line.SpeakerCharacterId) ? null : line.SpeakerCharacterId;
        var hero = who == Player.CharacterId; var speaker = who is null || hero ? null : ActorOf(who);
        // Who speaks now, then those who will: the faces beside the words.
        var others = told.Lines.Skip(at).Concat(told.Lines.Take(at)).Select(l => l.SpeakerCharacterId).OfType<string>().Where(c => c.Length > 0 && c != Player.CharacterId).Distinct().Take(4).ToList();
        return new() { DialogueId = SceneTalk + told.Id, NodeId = at.ToString(System.Globalization.CultureInfo.InvariantCulture), NpcId = others.FirstOrDefault() ?? "narrator", SpeakerId = hero ? PlayerId : who, Participants = others,
            SpeakerName = who is null ? "" : hero ? characters[Player.CharacterId].Name : speaker is null ? characters.GetValueOrDefault(who)?.Name ?? "" : NameIn(speaker), Text = line.Text, Emotion = who is null ? null : Emotions.Of(line.Text, line.Emotion, line.Loud == true),
            Choices = [new() { Id = NextLine, Text = "Дальше", Available = true }, new() { Id = SkipScene, Text = "Пропустить", Available = true }] };
    }
    /// <summary>The player hurries the scene: to the next line, or past all of it. What it leads to happens either way.</summary>
    private void AnswerStage(string? choice)
    {
        if (OnStage is not { } told) return;
        if (choice == NextLine) scene = scene! with { Rest = 0 }; else if (choice == SkipScene) { scene = null; ApplyEffects(told.EndEffects, told.Id, "end"); }
    }
    /// <summary>What the hero does not do while watching: walk off, fight, meddle.</summary>
    private static bool NotOnStage(string order) => order is "moveTo" or "attack" or "strike" or "charge" or "cast" or "guard" or "jump" or "dodge" or "approach" or "interact" or "openDoor" or "knockDoor" or "leaveRoom" or "toggleCombat" or "sitThing" or "lookThing" or "readThing" or "liftThing" or "smashThing" or "drinkThing" or "takeItem" or "takeAll" or "startDialogue" or "wait";
    private bool IsCompanionLost() => companion is { LostFor: > 0 };

    // ---------- Now here, now there ----------
    private Dictionary<string, List<PresencePlace>>? homes;
    private Dictionary<string, List<PresencePlace>> Homes => homes ??= project.Placements.Where(p => p.Kind == "npc" && p.Overrides?.Presence is not null).ToDictionary(p => p.Id, p => p.Overrides!.Presence!.Places, StringComparer.Ordinal);
    private PresencePlace? PlaceNow(List<PresencePlace> places) { foreach (var place in places) if (place.Conditions.All(Condition)) return place; return null; }
    private bool SeesPlace(double x, double z) => (x < 0) == (Player.X < 0) && (x >= 0 ? Distance(Player.X, Player.Z, x, z) <= OutOfSight : RoomAt(x, z)?.Id == RoomAt(Player.X, Player.Z)?.Id);
    /// <summary>The door of a house by such a place: people come out of it and go in by it when the hero is looking.</summary>
    private WorldDoor? DoorBy(double x, double z) => x < 0 ? null : DoorsById.Values.Where(d => d.Up <= 0 && Distance(d.Foot.X, d.Foot.Z, x, z) <= NearDoor).MinBy(d => Distance(d.Foot.X, d.Foot.Z, x, z));
    private const double NearDoor = 16;
    /// <summary>Walks to the way out of the hero's sight; true when there.</summary>
    private bool GoesOut(Actor one)
    {
        double x, z;
        if (RoomAt(one.X, one.Z) is { } room) { (x, z) = Rooms.Exit(room); z -= .6; } else if (DoorBy(one.X, one.Z) is { } door) (x, z) = StepOf(door); else return false;
        (one.HomeX, one.HomeZ) = (x, z); return Distance(one.X, one.Z, x, z) <= 1.6;
    }
    private void KeepPresence(bool atOnce)
    {
        if (Homes.Count == 0) return;
        foreach (var (id, places) in Homes)
        {
            if (Find(id) is { } hanged && places.Any(p => p.Pose is Hanged or Lying)) { KeepHanged(hanged, places, atOnce); continue; }
            if (Find(id) is not { Alive: true } one || InTale(one) || one.Team == "hostile" || activeDialogue is not null && (activeDialogue.NpcId == one.Id || activeDialogue.NpcId == one.CharacterId)) continue;
            var place = PlaceNow(places); var away = Indoors(one); one.Pose = place?.Pose; var seen = !away && !atOnce && SeesPlace(one.X, one.Z);
            if (place is null)
            {
                if (away) continue;
                // One the hero looks at goes out by the door; where there is none they wait until nobody looks.
                if (seen && !GoesOut(one)) continue;
                one.X = one.HomeX = IndoorsX; one.HomeZ = one.Z; one.Way = null; one.Gesture = null; continue;
            }
            if (!away && Distance(one.HomeX, one.HomeZ, place.X, place.Z) < .01) { if (one.Pose is not null && place.Facing is { } side && !one.Moving && Distance(one.X, one.Z, one.HomeX, one.HomeZ) < .6) (one.FacingX, one.FacingZ) = (side == "left" ? -1 : 1, 0); continue; }
            if (seen && !SeesPlace(place.X, place.Z)) { if (!GoesOut(one)) continue; seen = false; }
            else if (!seen && !atOnce && SeesPlace(place.X, place.Z))
            {
                // Comes into view through a door, out of a house or into a room; without one, when nobody looks.
                double fromX, fromZ; if (RoomAt(place.X, place.Z) is { } inner) { (fromX, fromZ) = Rooms.Exit(inner); fromZ -= .8; } else if (DoorBy(place.X, place.Z) is { } out_) (fromX, fromZ) = StepOf(out_); else continue;
                (one.X, one.Z) = (fromX, fromZ); one.Up = 0; one.PushX = one.PushZ = 0; seen = true;
            }
            (one.HomeX, one.HomeZ) = (place.X, place.Z); one.Way = null; if (seen) continue; // They walk over.
            (one.X, one.Z) = (place.X, place.Z); one.Up = 0; one.PushX = one.PushZ = 0; if (place.Facing is { } to) (one.FacingX, one.FacingZ) = (to == "left" ? -1 : 1, 0);
        }
    }

    /// <summary>The pose of one found hanged. Somebody apart from the living one: a body from the first, that never lies down, rots or is searched.</summary>
    public const string Hanged = "hanged";
    /// <summary>One whom the hero is to find dead on the ground: the same, only lying.</summary>
    public const string Lying = "lying";
    private void KeepHanged(Actor body, List<PresencePlace> places, bool atOnce)
    {
        (body.Hp, body.Action, body.ActionTime, body.Respawn, body.Moving) = (0, "dead", CorpseLying, 0, false);
        var place = PlaceNow(places); if (!atOnce && !Indoors(body) && SeesPlace(body.X, body.Z)) return; // While the hero looks nothing changes.
        body.Pose = place?.Pose;
        if (place is null) { body.X = body.HomeX = IndoorsX; body.HomeZ = body.Z; return; }
        if (!atOnce && SeesPlace(place.X, place.Z)) return;
        (body.X, body.Z) = (body.HomeX, body.HomeZ) = (place.X, place.Z); body.Up = 0; (body.FacingX, body.FacingZ) = (place.Facing == "left" ? -1 : 1, 0);
    }

    // ---------- One who comes for the hero ----------
    private void KeepHunters()
    {
        for (var i = hunters.Count - 1; i >= 0; i--)
        {
            var hunt = hunters[i]; var hero = Player; if (Find(hunt.ActorId) is not { Alive: true } one) { hunters.RemoveAt(i); continue; }
            var far = SamePlace(one, hero) ? Distance(one, hero) : double.MaxValue;
            void Now(string stage) => hunters[i] = hunt with { Stage = stage };
            void Attack() { Now("fight"); one.Team = "hostile"; one.LastAttackerId = hero.Id; Realize(one); one.Gesture = null; }
            switch (hunt.Stage)
            {
                case "seek":
                    if (!hero.Alive || hero.X < 0 || hero.ArenaRunId is not null) break;
                    if (far > OutOfSight * 1.6 && BesideWay(hero) is { } spot) { (one.X, one.Z) = spot; one.Up = 0; one.Way = null; }
                    else if (far <= HunterSpeaks && activeDialogue is null) { if (hunt.SceneId is { } words && ScenesById.ContainsKey(words)) { scene = new() { SceneId = words, Line = 0, Rest = 0 }; Now("speak"); } else Attack(); }
                    break;
                case "speak": if (scene?.SceneId != hunt.SceneId || one.LastAttackerId == hero.Id) { if (scene?.SceneId == hunt.SceneId) scene = null; Attack(); } else if (far > HunterLoses) Lose(); break;
                case "fight": if (!hero.Alive || far > HunterLoses) Lose(); break;
                case "lost":
                    // Nobody stands in a field for ever: once out of sight they are at home again, and still an enemy.
                    if (far > OutOfSight * 1.6 && Homes.TryGetValue(one.Id, out var places) && PlaceNow(places) is { } home && Distance(one.X, one.Z, home.X, home.Z) > 6 && !SeesPlace(home.X, home.Z)) { Put(one, home.X, home.Z); (one.HomeX, one.HomeZ) = (home.X, home.Z); }
                    if (hero.Alive && hero.ArenaRunId is null && far <= HunterFinds) { Shout(one, "Вот ты где!"); Attack(); } break;
            }
            void Lose()
            {
                if (hero.Alive) Shout(one, "Беги! Я тебя всё равно найду!"); if (scene?.SceneId == hunt.SceneId) scene = null; Now("lost"); one.Team = "hostile"; one.LastAttackerId = null; one.LastTargetId = null; one.Engaged = false; one.Aware = false; one.Notice = 0; flags.Add(one.CharacterId + "_lost_hero");
            }
        }
    }
    private void HunterBrain(Actor one, HunterState hunt, double dt)
    {
        one.Work = null; one.Scared = false; var hero = Player; if (one.Action != "idle") return;
        if (hunt.Stage == "seek") { if (hero.Alive && SamePlace(one, hero) && Distance(one, hero) > HunterSpeaks - 1) GoTo(one, hero.X, hero.Z, dt * 1.5); }
        else if (Distance(one, hero) > 3) GoTo(one, hero.X, hero.Z, dt); else Face(one, hero.X, hero.Z);
    }
    /// <summary>A place out of view from which one can walk to the hero.</summary>
    private (double X, double Z)? BesideWay(Actor hero)
    {
        for (var i = 0; i < 16; i++)
        {
            var turn = (i + Tick / 30 % 16) * Math.Tau / 16; double x = hero.X + Math.Cos(turn) * HunterComes, z = hero.Z + Math.Sin(turn) * HunterComes;
            if (Within((0, 0, Width, Depth), x, z, 1) && CanStand(x, z) && ClearLine(x, z, hero.X, hero.Z)) return (x, z);
        }
        return null;
    }

    /// <summary>Someone cries murder: every guard who hears it comes for the hero, to the door too when it happened under a roof.</summary>
    private void CallGuards(long fine)
    {
        var hero = Player; if (hero.ArenaRunId is not null) return; lawFine += fine; lawLevel = 2; lawLeft = WantedFor; summoner = null; if (lawGuard is not null) lawGuard = null;
        var (x, z) = hero.X < 0 && enteredDoorId is { } id && DoorsById.TryGetValue(id, out var door) ? door.Foot : (hero.X, hero.Z);
        foreach (var guard in actors) if (guard.Alive && IsGuard(guard) && Distance(guard.X, guard.Z, x, z) <= CallHeard * 4) { guard.Team = "hostile"; guard.Mood = null; Realize(guard); }
    }

    private void RestoreTales(GameWorldState state)
    {
        companion = state.Companion is { } with && Find(with.ActorId) is not null ? with : null; scene = state.Scene is { } told && ScenesById.ContainsKey(told.SceneId) ? told : null;
        brawl = state.Brawl is { } fight && Find(fight.ActorId) is { Alive: true } ? fight : null; if (activeDialogue?.DialogueId == HostTalk) activeDialogue = null;
        hunters.Clear(); hunters.AddRange(state.Hunters.Where(h => Find(h.ActorId) is not null)); flagTimes.Clear(); foreach (var one in state.FlagTimes) flagTimes[one.Id] = one.Tick;
    }
}
