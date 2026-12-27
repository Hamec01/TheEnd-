using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// What a fight leaves on a body: arrows standing in it or in its shield, blood on the clothes, cuts and scrapes on the face. Places are
/// shares of the part's own picture, so a mark goes with the part when the body turns, bends or falls. Only what is seen: the rules do not know of it.
/// </summary>
public sealed class BodyMarks
{
    /// <summary>An arrow in the chest, in the head or in the shield: where it went in, and which way it flew, for the figure looking right.</summary>
    public readonly record struct Arrow(bool InShield, double U, double V, double DirX, double DirY, double Shown, bool InHead = false);
    /// <summary>Kind, on the body: "blood", "smear", "chop" of a heavy blade, "pierce" under an arrow, "bruise"; on the face: "cut", "scrape", "face-splash", "face-chop", "face-bruise".</summary>
    public readonly record struct Wound(string Kind, bool Face, double U, double V, double Turn, int Look);

    /// <summary>Arrows stay this long after the last blow the body took: the whole fight, and a little after it. The last second they fade.</summary>
    public const double ArrowSeconds = 25, ArrowFade = 1;
    public const int MaxArrows = 6, MaxOnClothes = 5, MaxOnFace = 3;
    /// <summary>Places on the face free of eyes and brim: the cheeks and the chin.</summary>
    private static readonly (double U, double V)[] FaceSpots = [(.475, .69), (.615, .685), (.56, .74)];
    /// <summary>Under a helmet the far cheek is behind its nose guard: that mark is seen lower, beside the chin.</summary>
    public static (double U, double V) UnderHelmet(Wound wound) => wound.V > .715 ? (wound.U - .055, wound.V + .005) : wound.U > .57 ? (.6, .75) : (wound.U, wound.V);
    /// <summary>The breadth of a chest picture, metres: turns the place of a blow into a share of it.</summary>
    private const double ChestWide = 1.3;

    private sealed class Body
    {
        public readonly List<(bool InShield, bool InHead, double U, double V, double DirX, double DirY)> Arrows = [];
        public readonly List<(Wound Mark, double Healed)> Wounds = [];
        public double StruckAt = double.NegativeInfinity; public bool Dead; public int Faces;
    }
    private readonly Dictionary<string, Body> bodies = [];
    /// <summary>Everybody seen so far: one met already dead has fallen before this game was loaded.</summary>
    private readonly HashSet<string> met = new(StringComparer.Ordinal);
    public void Clear() { bodies.Clear(); met.Clear(); }

    /// <summary>A blow has reached the body: a wound, a bruise that came through a block, or an arrow caught by the shield.</summary>
    internal void Struck(GameEvent e, ActorState target, bool left, double dx, double dz, bool bruise, int seed, double now)
    {
        var body = bodies.TryGetValue(target.Id, out var known) ? known : bodies[target.Id] = new();
        body.StruckAt = now; var side = left ? -1 : 1; double Roll(int salt) => CombatFeel.Roll(seed, 77, salt);
        if (e.Shot == true && (e.Kind == "block" || !bruise))
        {
            // Flown straight down or up the picture an arrow would hide behind the head or be seen end-on: it is shown standing out to a side.
            var y = Math.Clamp(dz, -.6, .6); var x = (Math.Abs(dx) > .05 ? Math.Sign(dx) : Roll(0) < .5 ? -1 : 1) * side * Math.Sqrt(1 - y * y);
            var shield = e.Kind == "block";
            // In the head it stands over the brow, or at the back of the skull when it came from behind: never in the eyes.
            var head = !shield && e.Headshot == true;
            var (u, v) = shield ? (.35 + Roll(1) * .3, .35 + Roll(2) * .3) : head ? ((x > 0 ? .33 : .64) + (Roll(1) - .5) * .06, .42 + Roll(2) * .09) : Place();
            if (body.Arrows.Count >= MaxArrows) body.Arrows.RemoveAt(0);
            body.Arrows.Add((shield, head, u, v, x, y));
            if (head) Face("cut");
            else if (!shield) { Add(new("pierce", false, u, v, 0, seed), MaxOnClothes); if (Marked()) Face("cut"); }
            return;
        }
        if (e.Kind == "block") return;
        var (atU, atV) = Place(); void Body(string kind) => Add(new(kind, false, atU, atV, (Roll(6) - .5) * .8, seed), MaxOnClothes);
        // Fists and what comes through a block leave bruises and scrapes, not blood.
        if (bruise || e.Blunt == true) { Body("bruise"); if (bruise || body.Wounds.Count(w => w.Mark.Face) == 0 || Marked()) Face(Roll(7) < .6 ? "face-bruise" : "scrape"); return; }
        var heavy = e.Heavy == true; Body(heavy ? "chop" : Roll(8) < .5 ? "blood" : "smear");
        if (Marked()) Face(heavy ? "face-chop" : Roll(7) switch { < .45 => "cut", < .75 => "face-splash", _ => "scrape" });

        // The first blood is on the clothes; the second wound marks the face too, the next ones now and then, a heavy blow more often.
        bool Marked() => body.Wounds.Count == 2 || body.Wounds.Count > 2 && Roll(3) < (e.Heavy == true ? .7 : .4);
        void Face(string kind)
        {
            var spot = FaceSpots[(body.Faces++ + (target.Id.Length & 1)) % FaceSpots.Length];
            Add(new(kind, true, spot.U + (Roll(4) - .5) * .02, spot.V + (Roll(5) - .5) * .015, (Roll(6) - .5) * 1.2, seed), MaxOnFace);
        }

        (double, double) Place()
        {
            var off = Math.Clamp(((e.ContactX ?? target.X) - target.X) / ChestWide * .7, -.24, .24) * side;
            return (.5 + off + (Roll(1) - .5) * .08, .45 + Roll(2) * .3);
        }
        void Add(Wound mark, int most)
        {
            if (body.Wounds.Count(w => w.Mark.Face == mark.Face) >= most) body.Wounds.RemoveAt(body.Wounds.FindIndex(w => w.Mark.Face == mark.Face));
            // Gone once healing has given back what this blow took.
            body.Wounds.Add((mark, Math.Min(target.MaxHp, target.Hp + (e.Amount ?? 0)) - .01));
        }
    }

    /// <summary>Marks are not saved: a body found lying gets blood of its own, the same every time.</summary>
    private void Fallen(ActorState actor)
    {
        var seed = 0; foreach (var c in actor.Id) seed = unchecked(seed * 31 + c); seed &= 0x7fffff; double Roll(int salt) => CombatFeel.Roll(seed, 78, salt);
        var body = bodies[actor.Id] = new() { Dead = true };
        for (var i = 0; i < 2; i++) body.Wounds.Add((new(Roll(i) < .5 ? "blood" : "smear", false, .36 + i * .2 + Roll(i + 4) * .1, .45 + Roll(i + 8) * .3, (Roll(i + 12) - .5) * .8, seed + i), actor.MaxHp));
    }

    /// <summary>Healing closes wounds, coming back to life starts anew, and a body left lying keeps its marks.</summary>
    internal void Follow(GameWorldState world, double now)
    {
        foreach (var actor in world.Actors)
        {
            if (!met.Add(actor.Id) || actor.Action != "dead" || bodies.ContainsKey(actor.Id)) continue;
            var of = actor.Id.IndexOf("-corpse-", StringComparison.Ordinal); if (of > 0 && met.Contains(actor.Id[..of])) continue;
            Fallen(actor);
        }
        if (bodies.Count == 0) return;
        foreach (var actor in world.Actors)
        {
            var at = actor.Id.IndexOf("-corpse-", StringComparison.Ordinal);
            if (at > 0 && !bodies.ContainsKey(actor.Id) && bodies.TryGetValue(actor.Id[..at], out var was) && was.Dead) { bodies[actor.Id] = was; bodies.Remove(actor.Id[..at]); }
        }
        foreach (var (id, body) in bodies.ToList())
        {
            if (world.Actors.Find(a => a.Id == id) is not { } actor) { bodies.Remove(id); continue; }
            var dead = actor.Action == "dead";
            if (body.Dead && !dead) { bodies.Remove(id); continue; }
            body.Dead = dead;
            if (now - body.StruckAt > ArrowSeconds) body.Arrows.Clear();
            if (!dead) body.Wounds.RemoveAll(w => actor.Hp >= w.Healed);
            if (body.Arrows.Count == 0 && body.Wounds.Count == 0) bodies.Remove(id);
        }
    }

    public bool Any(string id) => bodies.ContainsKey(id);
    public IEnumerable<Arrow> Arrows(string id, double now) => bodies.TryGetValue(id, out var body)
        ? body.Arrows.Select(a => new Arrow(a.InShield, a.U, a.V, a.DirX, a.DirY, Math.Clamp((ArrowSeconds - (now - body.StruckAt)) / ArrowFade, 0, 1), a.InHead)) : [];
    public IEnumerable<Wound> Wounds(string id, bool face) => bodies.TryGetValue(id, out var body) ? body.Wounds.Where(w => w.Mark.Face == face).Select(w => w.Mark) : [];
}
