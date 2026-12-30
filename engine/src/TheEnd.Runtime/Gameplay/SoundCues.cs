using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// What the player should hear, worked out by comparing one state of the game with the one before: the rules themselves know nothing of sounds.
/// Names are those of the files in assets/sounds-v1; "step" is a footfall, whose sound depends on the ground.
/// </summary>
public sealed class SoundCues
{
    public readonly record struct Cue(string Name, double Loud = 1, double Pan = 0);
    /// <summary>Metres between footfalls, walking and running; how far a death is heard.</summary>
    public const double Stride = 1.05, RunningStride = 1.5, Earshot = 25;

    private GameWorldState? last; private GameEvent? heard; private double walked;
    public void Clear() { last = null; heard = null; walked = 0; }

    /// <summary>What sounds now. The first state after a start or a loaded save is only taken note of.</summary>
    public List<Cue> Read(GameWorldState now)
    {
        var cues = new List<Cue>(); var before = last; last = now;
        var from = heard is null ? now.Log.Count : now.Log.FindLastIndex(e => e == heard) + 1; if (now.Log.Count > 0) heard = now.Log[^1];
        if (before is null || ReferenceEquals(before, now)) return cues;
        void Once(string name, double loud = 1, double pan = 0) { if (!cues.Any(c => c.Name == name)) cues.Add(new(name, loud, pan)); }

        Things(before, now, Once);
        for (var i = from; i < now.Log.Count; i++)
        {
            var (kind, text) = (now.Log[i].Kind, now.Log[i].Text);
            if (kind == "error") Once("error");
            else if (kind is "quest" or "level") Once("notice");
            else if (kind == "item" && text.EndsWith("здоровья.", StringComparison.Ordinal)) Once("potion");
            else if (kind == "arena" && text.StartsWith("Победа", StringComparison.Ordinal)) Once("victory");
            else if (kind == "arena" && text.StartsWith("Поражение", StringComparison.Ordinal) || kind == "death" && text.StartsWith("Вы пали", StringComparison.Ordinal)) Once("fallen");
        }
        Blows(before, now, from, Once);
        if (before.Arena is null && now.Arena is not null) Once("fight");
        if (!Equals(before.SpentPoints, now.SpentPoints)) Once("confirm");
        Deaths(before, now, Once); Steps(before.Actors[0], now, Once);
        return cues;
    }

    private static void Things(GameWorldState before, GameWorldState now, Action<string, double, double> once)
    {
        long InBag(GameWorldState w) => w.BagStacks.Sum(s => s.Quantity); long OnGround(GameWorldState w) => w.GroundPouches.Where(p => p.BodyId is null).Sum(p => p.Stacks.Sum(s => s.Quantity));
        bool put = false, off = false;
        void Worn(string? was, string? on, string sound) { if (was == on) return; if (on is null) off = true; else { put = true; once(sound, 1, 0); } }
        Worn(before.EquippedWeaponId, now.EquippedWeaponId, "wield"); Worn(before.EquippedOffHandId, now.EquippedOffHandId, "wield"); Worn(before.EquippedArmorId, now.EquippedArmorId, "wear"); Worn(before.EquippedHeadId, now.EquippedHeadId, "wear"); Worn(before.EquippedHandsId, now.EquippedHandsId, "wear");
        if (off && !put) once("takeoff", 1, 0);
        var bought = now.ShopNpcId is not null && now.Gold < before.Gold; if (bought) once("buy", 1, 0); else if (now.Gold > before.Gold) once("gold", 1, 0);
        var more = InBag(now) - InBag(before);
        if (more > 0 && !bought && !off) once("pickup", 1, 0);
        else if (more < 0 && OnGround(now) > OnGround(before)) once("drop", 1, 0);
    }

    /// <summary>The fight: the air at every swing, and what the weapon met.</summary>
    private static void Blows(GameWorldState before, GameWorldState now, int from, Action<string, double, double> once)
    {
        var hero = now.Actors[0];
        void Near(string name, double loud, double x, double z)
        {
            var far = Math.Sqrt((x - hero.X) * (x - hero.X) + (z - hero.Z) * (z - hero.Z)); if (far < Earshot) once(name, loud * (1 - far / Earshot * .85), Math.Clamp((x - hero.X) / Earshot, -1, 1));
        }
        foreach (var actor in now.Actors.Where(a => a.Action == "active"))
            if (Math.Abs(actor.X - hero.X) < Earshot && before.Actors.FirstOrDefault(a => a.Id == actor.Id) is { } was && (was.Action != "active" || was.ActionId != actor.ActionId)) Near(actor.Heavy == true ? "swing_heavy" : "swing", actor.Heavy == true ? .6 : .4, actor.X, actor.Z);
        // The hero's own weapon is heard the moment it is raised: the answer to the click.
        if (hero is { Action: "windup", CastSkillId: null, AttackId: not "shot" } && before.Actors[0] is var held && (held.Action != "windup" || held.ActionId != hero.ActionId)) once("raise", .3, 0);
        foreach (var effect in now.Effects.Where(e => e.Kind == "arrow")) if (!before.Effects.Any(e => e.Id == effect.Id)) Near("bow", .5, effect.X, effect.Z);
        for (var i = from; i < now.Log.Count; i++)
        {
            var e = now.Log[i]; double x = e.X ?? hero.X, z = e.Z ?? hero.Z;
            if (e.Kind == "parry") Near("parry", .75, x, z);
            else if (e.Kind == "break") Near("guard_break", .8, x, z);
            else if (e.Kind == "block") Near("clang", .6, x, z);
            // What came through a guard has already sounded on it.
            else if (e.Kind == "hit" && e.Bleeding != true && e.Burning != true && e.SourceId is not null && !(i > 0 && now.Log[i - 1] is { Kind: "block" or "break" } met && met.TargetId == e.TargetId && met.Tick == e.Tick))
                Near(e.Shot == true ? "arrow_hit" : e.Blunt == true ? "punch" : e.Heavy == true ? "hit_heavy" : "hit", e.Heavy == true ? .95 : .7, x, z);
        }
    }

    private static void Deaths(GameWorldState before, GameWorldState now, Action<string, double, double> once)
    {
        var hero = now.Actors[0];
        foreach (var actor in now.Actors.Skip(1).Where(a => a.Action == "dead"))
        {
            var far = Math.Sqrt((actor.X - hero.X) * (actor.X - hero.X) + (actor.Z - hero.Z) * (actor.Z - hero.Z)); if (far > Earshot) continue;
            if (before.Actors.FirstOrDefault(a => a.Id == actor.Id) is { Action: not "dead" }) once("death", 1 - far / Earshot * .8, Math.Clamp((actor.X - hero.X) / Earshot, -1, 1));
        }
    }

    private void Steps(ActorState was, GameWorldState now, Action<string, double, double> once)
    {
        var hero = now.Actors[0]; var way = Math.Sqrt((hero.X - was.X) * (hero.X - was.X) + (hero.Z - was.Z) * (hero.Z - was.Z));
        // Carried to another place, in a leap or standing: no feet are heard, and the next step begins soon after the hero starts.
        if (way > 3 || hero.Action == "dead" || hero.CastSkillId is not null || !hero.Moving || now.Hop is not null) { walked = Stride * .7; return; }
        if (now.Sneaking == true) { walked += way; if (walked >= Stride) { walked %= Stride; once("step", .25, 0); } return; }
        walked += way; var stride = now.Sprinting == true ? RunningStride : Stride;
        if (walked < stride) return;
        walked %= stride; once("step", now.Sprinting == true ? 1 : .7, 0);
    }
}
