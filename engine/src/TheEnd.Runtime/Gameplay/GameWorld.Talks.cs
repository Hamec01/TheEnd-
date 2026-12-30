using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// People talk with each other and say a word to the hero. What about is chosen from the library by what is true: who they are, how they get on,
/// the hour, the weather, and the news each of them has seen or heard. News goes from mouth to mouth (<see cref="PropagateRumor"/>), nobody knows it by magic.
/// </summary>
public sealed partial class GameWorld
{
    /// <summary>Talks farther from the hero than this are not spoken aloud, metres; a guard speaks to the hero from this near.</summary>
    public const double TalkHeard = 20, AdviceNear = 5;
    /// <summary>How long news is told, days.</summary>
    public const int NewsLasts = 3;
    private const string NewsPrefix = "news:";
    private sealed record Conversation(string A, string B, List<(bool First, string Text)> Lines) { public int Next; public long At, Began; }
    private readonly List<Conversation> conversations = []; private readonly Queue<string> saidLately = []; private readonly Dictionary<string, long> spokeAt = new(StringComparer.Ordinal);
    private long talksRestUntil; private int spoken;

    private void Speak(Actor who, string text) { if (OnStage is not null) return; log.Add(new() { Tick = Tick, Kind = "say", Text = text, X = who.X, Z = who.Z - who.Up, SourceId = who.Id }); TrimLog(); }
    private bool Talking(string actorId) => conversations.Any(c => c.A == actorId || c.B == actorId);
    private double Dice(int salt) => Chance(Tick, ++spoken, salt) / 100.0 + Chance(Tick, spoken, salt + 1) / 10000.0;
    private void Remember(Speech speech) { saidLately.Enqueue(speech.Id); while (saidLately.Count > 30) saidLately.Dequeue(); }

    // ---------- News ----------
    private void Learn(string npcId, string kind, string about) => RecordNpcBelief(npcId, $"{NewsPrefix}{kind}:{about}:{WorldDay}", about, kind, "direct_observation", 100);
    /// <summary>Something happened: whoever of the people was near knows it.</summary>
    private void News(string kind, double x, double z, string about, double seen = 20)
    {
        if (x < 0 || Villages.Count == 0) return; var any = false;
        foreach (var state in npcStates.Values.ToList())
            if (state.Alive && ResolveNpcActor(state) is { Alive: true } actor && !IsBeast(actor) && actor.Team != "hostile" && Distance(actor.X, actor.Z, x, z) <= seen) { Learn(state.NpcId, kind, about); any = true; }
        // A pen torn in the night is found by whoever keeps it.
        if (!any && kind == "stock_killed" && npcStates.Values.Where(s => s.Alive && s.CurrentGoal == VillageLife).OrderBy(s => s.CurrentRole == Trades.Herder ? 0 : 1).ThenBy(s => s.NpcId, StringComparer.Ordinal).FirstOrDefault() is { } finder) Learn(finder.NpcId, kind, about);
    }
    private static string? NewsKind(string factId) => factId.StartsWith(NewsPrefix, StringComparison.Ordinal) ? factId.Split(':')[1] : null;
    private bool Knows(string npcId, string kind) => beliefsByNpc.TryGetValue(npcId, out var known) && known.Any(b => NewsKind(b.FactId) == kind && Tick - b.LearnedAtTick < NewsLasts * 24 * TicksPerHour);
    private bool KnowsAny(Actor actor, string kind) => (ResolveNpcState(actor.Id) ?? ResolveNpcState(actor.CharacterId)) is { } state && Knows(state.NpcId, kind);
    private void ForgetNews(string npcId)
    {
        if (!beliefsByNpc.TryGetValue(npcId, out var known)) return;
        foreach (var old in known.Where(b => NewsKind(b.FactId) is not null && Tick - b.LearnedAtTick > NewsLasts * 24 * TicksPerHour).ToList()) { known.Remove(old); npcBeliefs.Remove(old); }
    }
    private void NewsOfDeath(Actor dead)
    {
        var killer = dead.LastAttackerId is { } id ? Find(id) : null; if (killer is null || dead.ArenaRunId is not null) return;
        if (IsBeast(dead)) { if (killer.Id == PlayerId) { if (KindOf(dead) == "wolf") News("hero_wolf", dead.X, dead.Z, "wolf", 40); } else if (IsBeast(killer) && Beasts.LifeOf(KindOf(dead)!).Tame) News("stock_killed", dead.X, dead.Z, "stock"); }
        else if (dead.Team != "hostile" && killer.Id == PlayerId) News("hero_murder", dead.X, dead.Z, "hero"); else if (IsBeast(killer)) News("man_killed", dead.X, dead.Z, "wolf", 30);
    }
    /// <summary>The wood is empty of game and its hunters hungry.</summary>
    private bool WolvesHungry => bands.Values.Any(b => b.ArenaRunId is null && Beasts.LifeOf(b.Kind).Steals.Count > 0 && b.Members.Count > 0 && b.Members.Average(a => a.Hunger) >= StealAt);

    // ---------- What is true ----------
    private HashSet<string> TruthOf(string kind, NpcSocialState a, NpcSocialState? b)
    {
        var truth = new HashSet<string>(StringComparer.Ordinal) { "kind:" + kind, "time:" + (WorldHour switch { >= 5 and < 10 => "morning", >= 10 and < 18 => "day", >= 18 and < 22 => "evening", _ => "night" }) };
        if (Rain > .2) truth.Add("rain"); if (WolvesHungry) truth.Add("news:hungry");
        void About(string side, NpcSocialState who)
        {
            var p = who.Personality; void If(bool yes, string word) { if (yes) truth.Add($"{side}:{word}"); }
            If(p.Industriousness > 40, "hardworking"); If(p.Industriousness < -35, "lazy"); If(p.Courage > 45, "brave"); If(p.Courage < -35, "timid"); If(p.Greed > 45, "greedy"); If(p.Kindness > 40, "kind"); If(p.Temper > 45, "angry");
            If(p.Curiosity > 45, "curious"); If(p.Sociability > 55, "chatty"); If(p.Sociability < -30, "quiet"); If(p.Loyalty > 45, "loyal"); If(p.Suspicion > 45, "suspicious"); If(p.Whim > 45, "odd");
            truth.Add($"{side}:{who.CurrentRole}"); if (who.CurrentGoal != VillageLife) return;
            var loved = who.PreferredJobs.Contains(who.CurrentRole); If(loved && who.Needs.JobSatisfaction > 60, "happy_work"); If(!loved && who.CurrentRole.Length > 0, "dreams"); If(who.Needs.JobSatisfaction < 50, "unhappy");
            If(who.CurrentActivity == "work", "at_work"); If(WorldHour is >= 7 and < 17 && Skips(who, (int)WorldDay), "skips"); If(memoriesByNpc.GetValueOrDefault(who.NpcId)?.Any(m => m.Kind == "new_trade" && Tick - m.Tick < 48 * TicksPerHour) == true, "new_trade");
        }
        About("a", a); if (b is not null) { About("b", b); if (a.CurrentGoal == VillageLife && a.CurrentRole.Length > 0 && a.CurrentRole == b.CurrentRole) truth.Add("same_trade"); }
        foreach (var news in beliefsByNpc.GetValueOrDefault(a.NpcId) ?? []) if (NewsKind(news.FactId) is { } about && news.SubjectId != b?.NpcId && news.SubjectId != a.NpcId && Tick - news.LearnedAtTick < NewsLasts * 24 * TicksPerHour) truth.Add(NewsPrefix + about);
        return truth;
    }
    private (Dictionary<string, string> Names, Dictionary<string, bool> Women) WordsFor(NpcSocialState a, NpcSocialState? b, NpcSocialState? third)
    {
        string Trade(NpcSocialState who) => Trades.Of(who.CurrentRole)?.Call(IsWoman(who.CharacterId)) ?? who.Name;
        var names = new Dictionary<string, string> { ["a"] = a.Name, ["aw"] = Trade(a), ["dream"] = Trades.Of(a.PreferredJobs.FirstOrDefault())?.Call(IsWoman(a.CharacterId)) ?? "" }; var women = new Dictionary<string, bool> { ["a"] = IsWoman(a.CharacterId) };
        if (b is not null) { names["b"] = b.Name; names["bw"] = Trade(b); women["b"] = IsWoman(b.CharacterId); }
        if (third is not null) { names["third"] = third.Name; women["t"] = IsWoman(third.CharacterId); }
        return (names, women);
    }

    // ---------- Two of them ----------
    /// <summary>How these two get on today. Strangers become friends slowly, and hot heads fall out.</summary>
    private string? VillageMood(NpcSocialState a, NpcSocialState b, string kind)
    {
        if (kind == "romance" && (IsWoman(a.CharacterId) == IsWoman(b.CharacterId) || TakenBy(a.NpcId, b.NpcId) || TakenBy(b.NpcId, a.NpcId))) kind = "befriend";
        if (kind is "quarrel" or "reconcile" or "romance") return kind;
        double heat = Math.Max(0, Math.Max(a.Personality.Temper ?? 0, b.Personality.Temper ?? 0)), clash = Math.Abs(a.Personality.Industriousness - b.Personality.Industriousness) + Math.Abs(a.Personality.Honesty - b.Personality.Honesty);
        return Dice(71) < .01 + heat * .0008 + clash * .0002 ? "quarrel" : kind;
    }
    private bool TakenBy(string one, string but) => relationships.Any(r => r.FromNpcId == one && r.ToNpcId != but && (r.Affection ?? 0) >= 75 && memoriesByNpc.GetValueOrDefault(one)?.Any(m => m.Kind == "romance" && m.SubjectId == r.ToNpcId) == true);
    /// <summary>Said aloud when the hero is there to hear it; the ties change whether they are heard or not.</summary>
    private void SayAloud(NpcSocialState a, NpcSocialState b, string kind)
    {
        if (Villages.Count == 0 || Waiting || Tick < talksRestUntil || ResolveNpcActor(a) is not { Alive: true } one || ResolveNpcActor(b) is not { Alive: true } two || !Free(one) || !Free(two) || Distance(one, Player) > TalkHeard || Distance(one, two) > 6) return;
        var truth = TruthOf(kind, a, b); NpcSocialState? third = null;
        if (truth.Contains("news:trade") && beliefsByNpc[a.NpcId].LastOrDefault(n => NewsKind(n.FactId) == "trade" && n.SubjectId != a.NpcId && n.SubjectId != b.NpcId) is { } changed) third = ResolveNpcState(changed.SubjectId);
        if (third is null)
        {
            truth.Remove("news:trade");
            var edge = relationships.Where(r => r.FromNpcId == a.NpcId && r.ToNpcId != b.NpcId && ((r.Affection ?? 0) > 45 || (r.Resentment ?? 0) > 30)).OrderByDescending(r => (r.Resentment ?? 0) + (r.Affection ?? 0) * .5).FirstOrDefault();
            if (edge is not null && npcStates.TryGetValue(edge.ToNpcId, out third) && third is { Alive: true }) truth.Add((edge.Resentment ?? 0) > 30 ? "third:disliked" : "third:liked"); else third = null;
        }
        // Words of love and of anger only where there is love or anger.
        var fit = kind is "chat" ? Talks.Two : [.. Talks.Two.Where(t => t.When.Contains("kind:" + kind) || kind == "befriend" && !t.When.Any(w => w.StartsWith("kind:", StringComparison.Ordinal)))];
        if (Talks.Pick(fit, truth, saidLately, Dice(73)) is not { } speech) return;
        Remember(speech); var (names, women) = WordsFor(a, b, third);
        conversations.Add(new(one.Id, two.Id, [.. speech.Lines.Select(l => (l.StartsWith("а:", StringComparison.Ordinal), Talks.Fill(l[2..].Trim(), names, women)))]) { At = Tick + 6, Began = Tick });
    }
    private bool Free(Actor actor) => OnStage is null && actor.Action == "idle" && !actor.Scared && actor.Quarry is null && !Indoors(actor) && actor.Mends is null && actor.Work is null && !Talking(actor.Id) && !(activeDialogue is not null && Distance(actor, Player) < InteractDistance + 1);
    private void KeepTalks()
    {
        for (var i = conversations.Count - 1; i >= 0; i--)
        {
            var talk = conversations[i];
            if (Find(talk.A) is not { Alive: true, Action: "idle", Scared: false, Quarry: null } a || Find(talk.B) is not { Alive: true, Action: "idle", Scared: false, Quarry: null } b || lawLevel > 1 || Distance(a, b) > 9
                || Tick > talk.Began && Math.Min(a.Stood, b.Stood) < Tick) // Something more pressing has called one of them away.
                { conversations.RemoveAt(i); continue; }
            Face(a, b.X, b.Z); Face(b, a.X, a.Z); if (Tick < talk.At) continue;
            if (talk.Next >= talk.Lines.Count) { conversations.RemoveAt(i); talksRestUntil = Tick + 150 + (long)(Dice(77) * 200); continue; }
            var (first, text) = talk.Lines[talk.Next++]; Speak(first ? a : b, text); talk.At = Tick + 40 + text.Length * 3 / 2;
        }
    }

    // ---------- To the hero ----------
    /// <summary>One remark that fits. False when there is none.</summary>
    private bool Remark(Actor who)
    {
        if ((ResolveNpcState(who.Id) ?? ResolveNpcState(who.CharacterId)) is not { } state) return false;
        var truth = TruthOf("remark", state, null); var guard = IsGuard(who); if (guard) truth.Add("a:guard"); if (Player.Hp < Player.MaxHp * .45) truth.Add("hero:hurt"); if (CombatMode) truth.Add("hero:armed");
        var fit = Talks.One.Where(r => r.When.Contains("a:guard") == guard).ToList(); if (Talks.Pick(fit, truth, saidLately, Dice(81)) is not { } speech) return false;
        var (names, women) = WordsFor(state, null, null); Remember(speech); spokeAt[who.Id] = Tick; Face(who, Player.X, Player.Z);
        Speak(who, Talks.Fill(speech.Lines[(int)(Dice(83) * speech.Lines.Count) % speech.Lines.Count], names, women)); return true;
    }
    /// <summary>Every few seconds: a guard the hero passes says a word, not more often than once in a minute and a half.</summary>
    private void LookRound()
    {
        if (Waiting || !Player.Alive || lawLevel > 0 || activeDialogue is not null || Tick < talksRestUntil) return;
        foreach (var guard in actors)
            if (guard.Alive && IsGuard(guard) && guard.Team != "hostile" && Free(guard) && Distance(guard, Player) <= AdviceNear && (!spokeAt.TryGetValue(guard.Id, out var last) || Tick - last > 90 * 30) && Remark(guard)) { talksRestUntil = Tick + 120; return; }
    }
}
