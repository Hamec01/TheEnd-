using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// A weapon in the hero's hands among peaceful people. They keep away from it, each in their own way; a guard tells the hero to put it away, tells
/// once more, and then takes it for an attack. Nobody minds a weapon drawn against somebody: while an enemy or a beast of prey is near, all is well.
/// </summary>
public sealed partial class GameWorld
{
    /// <summary>From how far people mind a drawn weapon, how near they do not let it come, from how far a guard does. Metres.</summary>
    public const double WeaponMinded = 6, WeaponTooNear = 3, GuardMinds = 9;
    /// <summary>An enemy this near is reason enough to have a weapon out, metres.</summary>
    public const double ReasonNear = 18;
    /// <summary>When a guard who has told the hero to put the weapon away says it again, and when it stops talking; seconds.</summary>
    public const double AskedAgainAfter = 7, SeizedAfter = 14;
    /// <summary>What it costs to have made them take the weapon by force.</summary>
    public const long DrawnFine = 40;
    private const double MindedAgain = 45;
    private string? disarmer; private double disarmFor; private long reasonAt = -1; private bool reasonNow;
    private readonly Dictionary<string, long> mindedAt = [];

    /// <summary>The hero walks about with a bare weapon and there is nobody to use it on.</summary>
    private bool ScaresPeople()
    {
        var hero = Player; if (!CombatMode || EquippedWeaponId is null || !hero.Alive || hero.ArenaRunId is not null || hero.X < 0) return false;
        if (reasonAt != Tick)
        {
            reasonAt = Tick; reasonNow = false;
            foreach (var one in actors) if (one.Alive && one.Team == "hostile" && !IsGuard(one) && one.ArenaRunId is null && Distance(one, hero) <= ReasonNear && !(KindOf(one) is { } kind && Beasts.LifeOf(kind).Timid)) { reasonNow = true; break; }
        }
        return !reasonNow;
    }

    /// <summary>What a peaceful person does about it. False when they go on with their own affairs.</summary>
    private bool MindsWeapon(Actor actor, double dt)
    {
        if (!CombatMode || IsGuard(actor) || HoldsFights(actor.CharacterId) || actor.Action != "idle" || actor.ArenaRunId is not null || Indoors(actor) || Distance(actor, Player) is var far && far > WeaponMinded || !ScaresPeople() || !ClearLine(actor, Player)) return false;
        var hero = Player; var soul = (ResolveNpcState(actor.Id) ?? ResolveNpcState(actor.CharacterId))?.Personality; var timid = soul?.Courage < -35; var brave = soul?.Courage > 45;
        if (!mindedAt.TryGetValue(actor.Id, out var before) || Tick - before > MindedAgain / TickSeconds)
        {
            mindedAt[actor.Id] = Tick; Face(actor, hero.X, hero.Z);
            // One cries out, not the whole street at once.
            if (Tick >= talksRestUntil || timid) { talksRestUntil = Tick + 60; var words = timid ? TimidWords : brave ? BraveWords : PlainWords; var text = words[Roll(Tick, actor, 31) * words.Length / 100]; if (timid) Shout(actor, text); else Speak(actor, text); }
            if (timid) { Scare(actor, hero, 4); return true; }
        }
        if (brave || far > WeaponTooNear + .8) { if (Tick - mindedAt[actor.Id] > 2.5 / TickSeconds) return false; actor.Work = null; actor.Scared = true; Face(actor, hero.X, hero.Z); return true; }
        // Backs off with its face to the blade; with a wall behind it, it only looks. A little farther off it stands and waits, or it would step to and fro on the spot.
        // A blade already raised freezes it: one who backs off without end could never be struck.
        // Scared: the day's round would lead it straight back otherwise.
        actor.Work = null; actor.Scared = true; var (ax, az) = Direction(hero.X, hero.Z, actor.X, actor.Z); if (far <= WeaponTooNear && hero.Action is not ("windup" or "active" or "charge")) MoveToward(actor, actor.X + ax * 2, actor.Z + az * 2, dt * .35); Face(actor, hero.X, hero.Z); return true;
    }
    private static readonly string[] TimidWords = ["Ой! Не трогай меня!", "Помогите! С оружием!", "Не надо! Возьми что хочешь!"], BraveWords = ["Убери железку. Не пугаешь.", "И что ты этим хочешь сказать?"],
        PlainWords = ["Эй, убери оружие. Тут люди живут.", "Ты чего с оружием? Убери.", "Не подходи с этим."];

    /// <summary>A guard has the hero put the weapon away. True while it is busy with that.</summary>
    private bool Disarms(Actor guard, double dt)
    {
        var hero = Player;
        if (disarmer is null)
        {
            if (!CombatMode || lawLevel == 2 || lawGuard is not null || summoner is not null || guard.Action != "idle" || guard.Quarry is not null || Distance(guard, hero) > GuardMinds || !ScaresPeople() || OffPost(guard) || !Witnesses(guard)) return false;
            disarmer = guard.Id; disarmFor = 0; Face(guard, hero.X, hero.Z); Shout(guard, "Эй! Убери оружие. Здесь не поле боя.");
        }
        if (disarmer != guard.Id) return false;
        guard.GoesHome = true;
        if (!CombatMode) { disarmer = null; Speak(guard, lawLevel == 1 ? "То-то же. Ещё раз — и пойдёшь под стражу." : "Вот так. Ступай с миром."); return true; }
        if (!ScaresPeople() || Distance(guard, hero) > GuardMinds * 2 || OffPost(guard)) { disarmer = null; return true; }
        var was = disarmFor; disarmFor += dt;
        if (was < AskedAgainAfter && disarmFor >= AskedAgainAfter) Shout(guard, "Последний раз говорю: убери оружие!");
        if (disarmFor >= SeizedAfter) { disarmer = null; lawFine += DrawnFine; Shout(guard, "Не понимаешь по-хорошему? Взять его!"); Pursue(); return true; }
        if (guard.Action != "idle") return true;
        if (Distance(guard, hero) > SpeaksNear + .6) GoTo(guard, hero.X, hero.Z, dt); else Face(guard, hero.X, hero.Z);
        return true;
    }
    private bool OffPost(Actor guard) => (guard.X < 0) != (Player.X < 0) || Distance(Player.X, Player.Z, guard.HomeX, guard.HomeZ) > GuardLeash;
    /// <summary>The one who asked is gone, or has other things to do than to ask.</summary>
    private void KeepDisarm() { if (disarmer is not null && (lawLevel == 2 || !Player.Alive || Find(disarmer) is not { Alive: true, Team: not "hostile" })) disarmer = null; }
}

/// <summary>What the player is told about the guards: what they want, and what to do about it.</summary>
public static class LawWords
{
    public readonly record struct Notice(string Title, string Hint, bool Hot, bool ShowsGuard);
    public static Notice? Of(GameWorldState world)
    {
        if (world.Law is not { } law || world.ActiveDialogue?.DialogueId == GameWorld.LawTalk || world.Actors[0].Action == "dead") return null;
        if (law.DisarmGuardId is not null) return new("Стража требует убрать оружие", $"Z — убрать. Осталось {Math.Max(1, Math.Ceiling(GameWorld.SeizedAfter - (law.DisarmFor ?? 0))):0} с", true, false);
        if (law.Level == 0) return null;
        if (law.Level == 1) return law.Summons == true ? new("К вам идёт стражник", "Дождитесь его: побег сочтут за вину", true, true) : new($"Стража вас предупредила · ещё {Left(law.Left)}", "Второй раз возьмут под стражу", false, false);
        var title = $"Вас ищет стража · штраф {law.Fine} · ещё {Left(law.Left)}";
        if (law.Refused == true) return new(title, "Договориться уже нельзя: скройтесь и переждите", true, true);
        if (law.Deaf is > 0) return new(title, "Стража пока не слушает. Держитесь подальше", true, true);
        return new(title, world.CombatMode ? "Уберите оружие (Z) и щёлкните по стражнику: заплатите или отсидите" : "Щёлкните по стражнику: заплатите или отсидите. Или переждите подальше", true, true);
    }
    public static string Left(double seconds) => seconds > 60 ? $"{Math.Ceiling(seconds / 60):0} мин" : $"{Math.Max(5, Math.Ceiling(seconds / 5) * 5):0} с";
}
