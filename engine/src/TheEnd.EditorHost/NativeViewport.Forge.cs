using System.IO;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>The smithy: its painted hearth, bellows, anvil, barrel and grindstone; the places, the glowing blank, the running spot, the sparks. The rules are in <see cref="Forging"/>.</summary>
public sealed partial class NativeViewport
{
    /// <summary>Metres of the world the window shows from top to bottom at the smithy.</summary>
    private const float ForgeView = 10; private const float BladeUp = .4f;
    private bool smithing; private float forgeNear, forgeEye; private double forgeFrame, markedAt = -9, bellowsAt; private long marksSeen = -1;
    /// <summary>How far the coals are blown up, 0 to 1; the turn of the grindstone in cells of its sheet and how fast it runs: it is heavy and stops by and by.</summary>
    private float blown, stoneTurn, stoneRuns;
    /// <summary>The slider of the fitting under the pressed button, -1 when none; and the last sword shown there, kept while the next one is being put together.</summary>
    private int fitRow = -1; private string? fitShown; private readonly HashSet<string> fitSeen = [];

    private void ComeToForge(GameWorldState world)
    {
        var dt = (float)Math.Clamp(feelNow - forgeFrame, 0, .1); forgeFrame = feelNow; var hero = world.Actors[0];
        var near = world.Forge is { } f && Math.Abs(hero.X - f.X) < 5.5 && Math.Abs(hero.Z - f.Z) < 2 && !world.CombatMode; if (near) forgeEye = (float)world.Forge!.X; forgeNear += ((near ? 1 : 0) - forgeNear) * (1 - MathF.Exp(-dt * 4)); if (!near && forgeNear < .004f) forgeNear = 0;
        string? works = world.Forge is { Held: true } held && !Forging.Over(held) ? Forging.At(held, hero.X, hero.Z) : null; blown += ((works == Forging.Hearth ? 1 : 0) - blown) * (1 - MathF.Exp(-dt * 2.5f));
        stoneRuns += ((works == Forging.Stone && world.Forge!.Stage == Forging.Grinds ? StoneRun : 0) - stoneRuns) * (1 - MathF.Exp(-dt * 2.2f)); if (stoneRuns < .3f) stoneRuns = 0; stoneTurn = (stoneTurn + stoneRuns * dt) % StoneCells;
        // The swords only tried on in the fitting give their pictures back; the one that was taken is in the bag and keeps its own.
        if (fitSeen.Count > (near && world.Forge is { } open && Forging.Over(open) ? 8 : 0) && world.Forge?.Stage != Forging.Fits)
        {
            var taken = world.Forge is { } last ? LookIn(last) : null;
            foreach (var id in fitSeen) if (id != taken && rigTextures.Remove(id, out var tried)) { tried.Dispose(); rigTexturesLoading.Remove(id); }
            fitSeen.Clear(); fitShown = null;
        }
        if (!near || world.Forge is not { } there || !Forging.Over(there)) shelfKind = null;
        if (world.Forge is not { } forge) { marksSeen = -1; return; }
        if (marksSeen >= 0 && forge.Marks != marksSeen) { markedAt = feelNow; if (ForgeSound(forge.Mark) is { } sound) PlaySound(sound, .9, 0, forge.Mark is "perfect" or "good" ? Math.Min(.6, forge.Combo * .045) : 0); }
        marksSeen = forge.Marks; var at = Forging.At(forge, hero.X, hero.Z);
        if (forge.Held && !Forging.Over(forge) && at is Forging.Hearth or Forging.Stone && feelNow - bellowsAt > (at == Forging.Stone ? .2 : .85) && (at == Forging.Hearth || forge.Stage == Forging.Grinds)) { bellowsAt = feelNow; PlaySound(at == Forging.Stone ? "forge_grind" : "forge_bellows", .5); }
    }
    private static string? ForgeSound(string mark) => mark switch { "perfect" => "forge_perfect", "good" => "forge_good", "miss" => "forge_miss", "cold" => "forge_cold", "burst" or "burn" => "forge_burst", "fold" => "forge_fold", "dip" => "forge_dip", "blue" => "forge_miss", "edge" => "click", "hard" or "done" => "confirm", "soft" or "softish" or "brittle" or "early" => "error", _ => null };

    /// <summary>Iron by its heat: grey, dark red, orange, yellow, white; on fire it flickers.</summary>
    private XColor Glow(double heat)
    {
        (double At, XColor C)[] steps = [(0, new(108, 112, 120)), (.22, new(112, 52, 44)), (.42, new(206, 62, 24)), (.68, new(250, 142, 36)), (.88, new(255, 224, 120)), (1, new(255, 252, 232))];
        if (heat >= 1) return XColor.Lerp(steps[^1].C, new(170, 210, 255), .5f + .5f * MathF.Sin((float)feelNow * 38));
        var n = 1; while (heat > steps[n].At) n++; return XColor.Lerp(steps[n - 1].C, steps[n].C, (float)((heat - steps[n - 1].At) / (steps[n].At - steps[n - 1].At)));
    }
    private void Block(float x, float y, float w, float h, XColor c) => batch!.Draw(whitePixel!, new XPoint(x, y), null, c, 0, XPoint.Zero, new XPoint(w, h), SpriteEffects.None, 0);
    private void Spot(XPoint at, float w, float h, XColor c) => batch!.Draw(circle!, at, null, c, 0, new XPoint(CircleSize / 2f), new XPoint(w, h) / CircleSize, SpriteEffects.None, 0);

    // ---------- The things of the yard, among everything else that stands ----------
    private const int ForgeHearth = int.MaxValue, ForgeThings = int.MaxValue - 1; private const float PicturePerMetre = 200, HearthFoot = -.3f, ThingsFoot = .5f, CoalsUp = .93f, ToolsUp = 3.1f;
    private const int StoneCells = 12, BellowsCells = 8; private const float StoneRun = 20, StoneTop = 1f, WaterUp = .7f, BellowsAside = 1.5f, BarrelLip = .62f;
    private static readonly XColor Stones = new(92, 86, 82), Dark = new(46, 42, 42), Wood = new(112, 76, 46), Iron = new(72, 76, 84), Bright = new(126, 130, 140);
    private readonly Dictionary<string, Texture2D?> forgePictures = new(StringComparer.Ordinal);
    /// <summary>A picture of smith-v1; null while it is not drawn, then the plain shapes stay.</summary>
    private Texture2D? ForgePicture(string name)
    {
        if (forgePictures.TryGetValue(name, out var known)) return known;
        try { using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "asset-packs", "smith-v1", name + ".png")); return forgePictures[name] = Texture2D.FromStream(device, stream); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException) { return forgePictures[name] = null; }
    }
    private void ClearForge() { foreach (var picture in forgePictures.Values) picture?.Dispose(); forgePictures.Clear(); ClearShelf(); }
    /// <summary>The picture with the middle of its lower edge here.</summary>
    private void Stand(Texture2D picture, float x, float foot, XColor colour) => batch!.Draw(picture, new XPoint(x, foot), null, colour, 0, new XPoint(picture.Width / 2f, picture.Height), 1 / PicturePerMetre, SpriteEffects.None, 0);
    /// <summary>One cell of a sheet of equal cells, or its mirror, with the middle of its lower edge here.</summary>
    private void StandCell(Texture2D sheet, int cells, int cell, float x, float foot, bool mirror = false) { var w = sheet.Width / cells; batch!.Draw(sheet, new XPoint(x, foot), new Microsoft.Xna.Framework.Rectangle(cell % cells * w, 0, w, sheet.Height), XColor.White, 0, new XPoint(w / 2f, sheet.Height), 1 / PicturePerMetre, mirror ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0); }
    private static float ForgeAt(ForgeState f, string id) => Forging.Stations.First(s => s.Id == id) is var s ? (float)(f.X + s.Dx + s.Aside) : 0;
    private void GatherForge(GameWorldState world, Func<double, double, double, bool> visible)
    {
        if (world.Forge is not { } f || !visible(f.X, f.Z, 6)) return; playDrawables.Add((f.Z + HearthFoot, ForgeHearth, false)); playDrawables.Add((f.Z + ThingsFoot, ForgeThings, false)); if (f is { X: < 0, SmithId: not null }) playDrawables.Add((f.Z + StoreFoot, ForgeShelf, false));
    }
    private void DrawHearth(ForgeState f, GameWorldState world)
    {
        if (f.X < 0 && ForgePicture("tool_wall") is { } tools) Stand(tools, ForgeAt(f, Forging.Anvil), (float)f.Z - ToolsUp, XColor.White); // In a house they hang on the wall.
        var x = ForgeAt(f, Forging.Hearth); var foot = (float)f.Z + HearthFoot; var time = (float)feelNow; var blast = f.Held && !Forging.Over(f) && Forging.At(f, world.Actors[0].X, world.Actors[0].Z) == Forging.Hearth; var beat = .5f + .5f * MathF.Sin(time * (blast ? 11 : 3));
        if (ForgePicture("forge_hearth") is { } hearth) Stand(hearth, x, foot, XColor.White); else { Block(x - 1, foot - .8f, 2, .8f, Stones); Spot(new(x, foot - .8f), 1.4f, .4f, Dark); }
        // Cold, red, blown yellow, and white under a white-hot blade: the next picture comes over the last as the bellows work.
        void Coals(string name, float share) { if (share > .01f && ForgePicture(name) is { } coals) Stand(coals, x, foot - CoalsUp + .3f, new(255, 255, 255, (int)(255 * Math.Clamp(share, 0, 1)))); }
        if (f.Stage == Forging.Empty) Coals("forge_coals_cold", 1);
        else { Coals("forge_coals_red", 1); Coals("forge_coals_yellow", .12f + .1f * beat + blown); Coals("forge_coals_white", blown * (float)Math.Clamp((f.Heat - Forging.Hot) / (Forging.White - Forging.Hot), 0, 1) * (.75f + .25f * beat)); }
        if (blast) for (var i = 0; i < 14; i++) { var age = (time * (.8f + .5f * Dice(7, i, 1)) + Dice(7, i, 2)) % 1; Spot(new(x - .45f + .9f * Dice(7, i, 3) + .06f * MathF.Sin(time * 5 + i), foot - CoalsUp - age * .55f), .035f, .035f, new(255, 200, 90, (int)(255 * (1 - age)))); }
        if (ForgePicture("forge_bellows") is { } bellows) StandCell(bellows, BellowsCells, blast ? (int)(time * 10) : 0, x - BellowsAside, foot + .12f, true);
    }
    /// <summary>The barrel; when a blade is in it, its near side comes over the blade once more, from the lip down.</summary>
    private void DrawTub(ForgeState f, bool nearSide = false)
    {
        if (ForgePicture("quench_water") is not { } tub) return; var from = nearSide ? tub.Height - (int)(BarrelLip * PicturePerMetre) : 0;
        batch!.Draw(tub, new XPoint(ForgeAt(f, Forging.Barrel), (float)f.Z + ThingsFoot), new Microsoft.Xna.Framework.Rectangle(0, from, tub.Width, tub.Height - from), XColor.White, 0, new XPoint(tub.Width / 2f, tub.Height - from), 1 / PicturePerMetre, SpriteEffects.None, 0);
    }
    private void DrawForgeThings(ForgeState f, GameWorldState world)
    {
        var foot = (float)f.Z + ThingsFoot; var ax = ForgeAt(f, Forging.Anvil);
        if (ForgePicture("anvil") is { } anvil) Stand(anvil, ax + .14f, foot, XColor.White);
        else { Block(ax - .34f, foot - .3f, .68f, .3f, Wood); Block(ax - .2f, foot - .5f, .4f, .24f, Iron); Block(ax - .62f, foot - .64f, 1.24f, .16f, Iron); Block(ax - .62f, foot - .64f, 1.24f, .04f, Bright); Block(ax + .62f, foot - .62f, .24f, .08f, Iron); }
        DrawTub(f); if (ForgePicture("grindstone") is { } stone) StandCell(stone, StoneCells, (int)stoneTurn, ForgeAt(f, Forging.Stone), foot);
    }
    /// <summary>What is being done there, over everybody.</summary>
    private void DrawForge(GameWorldState world, float px)
    {
        if (world.Forge is not { } f) return;
        var hero = world.Actors[0]; var z = (float)f.Z; var at = Forging.At(f, hero.X, hero.Z); var foot = z + ThingsFoot; var time = (float)feelNow; var turns = at == Forging.Stone && f.Held && f.Stage == Forging.Grinds;
        float hx = ForgeAt(f, Forging.Hearth), ax = ForgeAt(f, Forging.Anvil), bx = ForgeAt(f, Forging.Barrel), gx = ForgeAt(f, Forging.Stone);

        // The blank: where the smith has it.
        var heroAt = new XPoint((float)hero.X, (float)hero.Z); var side = DrawnLeft(hero) ? -1 : 1;
        if (f.Stage is not (Forging.Scrap or Forging.Empty))
        {
            var middle = at switch { Forging.Hearth => new XPoint(hx + .1f, z + HearthFoot - CoalsUp - .06f), Forging.Anvil => new XPoint(ax, z - BladeUp + .22f), Forging.Barrel => new XPoint(bx, foot - (f.Dipped ? .82f : 1.3f)), Forging.Stone => new XPoint(gx, foot - StoneTop), _ => heroAt + new XPoint(side * .55f, -.7f) };
            if (f.Stage is Forging.Done or Forging.Fits) { middle = heroAt + new XPoint(0, -.8f); if (!DrawPickedSword(f, middle, 1.15f, 1)) DrawBlank(f, middle, false); } else DrawBlank(f, middle, at == Forging.Barrel);
            if (f.Dipped) { DrawTub(f, true); var thick = (float)Math.Clamp((f.Heat - .1) / .6, .06, 1); for (var i = 0; i < 12; i++) { var up = (time * (.7f + .4f * Dice(3, i, 1)) + Dice(3, i, 2)) % 1; Spot(new(bx - .3f + .6f * Dice(3, i, 3), foot - WaterUp - up * 1.2f), .2f + up * .4f, .2f + up * .4f, new(230, 236, 240, (int)(150 * thick * (1 - up)))); } }
            if (at == Forging.Anvil && f.Stage == Forging.Works && f.Heat >= Forging.Workable) DrawSpot(f, new(ax, z - BladeUp + .22f), px);
            if (turns) for (var i = 0; i < 9; i++) { var age = (time * 4 + Dice(5, i, 1)) % 1; Spot(new XPoint(gx + (float)((f.Aim - .5) * Forging.Long(f)) + age * (.35f + .5f * Dice(5, i, 2)), foot - StoneTop + age * .3f * Dice(5, i, 3)), .035f, .035f, new(255, 220, 130, (int)(255 * (1 - age)))); }
        }
        if (world.CombatMode) return;
        // The hammer: raised over the pointer, down at the blow.
        var since = (float)(feelNow - markedAt); var left = (float)Forging.Long(f);
        if (at == Forging.Anvil && f.Stage == Forging.Works)
        {
            var down = since < .13f && f.Mark is "perfect" or "good" or "miss" or "cold"; var tip = down ? new XPoint(ax + (float)(f.MarkAt - .5) * left, z - BladeUp + .12f) : new XPoint(Math.Clamp(ScreenToWorld(mouse, playMatrix).X, ax - .9f, ax + .9f), z - BladeUp - .32f);
            var grip = tip + new XPoint(side * -.42f, down ? -.02f : -.26f); DrawLine(tip, grip, .05f, Wood); Block(tip.X - .09f, tip.Y - .1f, .18f, .2f, Iron); Block(tip.X - .09f, tip.Y + .06f, .18f, .04f, Bright);
        }
        if (since is >= 0 and < .75f) DrawSparks(f, new(ax + (float)(f.MarkAt - .5) * left, z - BladeUp + .22f), since);
    }
    private void DrawBlank(ForgeState f, XPoint middle, bool upright)
    {
        const int parts = 28; var sheet = ThingIn(f) != "sword"; float whole = (float)Forging.Long(f), shape = (float)f.Shape, thick = sheet ? .17f + .13f * shape : .17f - .07f * shape; var colour = Glow(f.Heat); var angle = upright ? MathF.PI / 2 : 0; var along = new XPoint(MathF.Cos(angle), MathF.Sin(angle)); var across = new XPoint(-along.Y, along.X);
        if (f.Heat > .3) { var warm = Glow(Math.Min(.95, f.Heat)); for (var i = 3; i > 0; i--) DrawLine(middle - along * whole * .5f, middle + along * whole * .5f, thick + i * .07f, new((int)warm.R, warm.G, warm.B, 26)); }
        if (!sheet) DrawLine(middle - along * (whole * .5f + .16f), middle - along * whole * .5f, .06f, new(80, 82, 88)); // The tang, for the tongs.
        for (var i = 0; i < parts; i++)
        {
            float a = i / (float)parts, b = (i + 1f) / parts, point = sheet ? .5f * shape * MathF.Pow(Math.Abs(a - .5f) * 2, 6) : Math.Max(0, (a - .78f) / .22f) * shape, rough = (1 - shape) * .035f * (Dice(11, i, 1) - .5f); var from = middle + along * (a - .5f) * whole; var to = middle + along * (b - .5f) * whole;
            DrawLine(from, to, Math.Max(.02f, thick * (1 - point * .85f) + rough), colour);
            if (f.Stage is Forging.Grinds or Forging.Done && f.Edge[Math.Min(9, i * 10 / parts)] is var ground && ground > 0) DrawLine(from + across * thick * .32f, to + across * thick * .32f, .03f, ground >= Forging.Blued ? new(70, 84, 170) : XColor.Lerp(new(120, 124, 130), new(240, 246, 255), (float)Math.Min(1, ground / Forging.Sharp)));
        }
        if (!sheet) DrawLine(middle - along * whole * .42f, middle + along * whole * .3f, .016f, XColor.Lerp(colour, XColor.Black, .25f));
        for (var i = 0; i < f.Cracks; i++) { var at = middle + along * whole * (-.3f + .27f * i); DrawLine(at - across * thick * .5f, at + across * thick * .1f + along * .03f, .02f, new(20, 16, 16)); DrawLine(at + across * thick * .1f + along * .03f, at + across * thick * .45f - along * .02f, .02f, new(20, 16, 16)); }
    }
    /// <summary>The spot runs to its place while the ring closes on it: strike when they meet.</summary>
    private void DrawSpot(ForgeState f, XPoint middle, float px)
    {
        var whole = (float)Forging.Long(f); var span = Forging.SpotSpan(f); var share = (float)(f.SpotTime / span); XPoint Place(double along) => middle + new XPoint((float)(along - .5) * whole, 0); var goal = Place(f.SpotTo); var now = Place(Forging.SpotNow(f));
        var ready = Math.Abs(f.SpotTime - span) <= Forging.PerfectTime; var colour = ready ? new XColor(255, 255, 255) : new XColor(255, 236, 170, 210); var line = Math.Max(px * 2.5f, .018f);
        DrawRing(goal, .1f + .42f * Math.Max(0, 1 - share), line, colour); DrawLine(goal - new XPoint(0, .17f), goal + new XPoint(0, .17f), line, new(255, 255, 255, 120));
        Spot(now, .15f, .15f, new(255, 255, 255, 235)); if (ready) Spot(goal, .3f, .3f, new(255, 255, 255, 120));
    }
    private void DrawSparks(ForgeState f, XPoint from, float age)
    {
        var (count, colour, far) = f.Mark switch { "perfect" => (30, new XColor(255, 226, 120), 1.5f), "good" => (16, new XColor(255, 150, 60), 1f), "miss" => (6, new XColor(200, 110, 70), .5f), "cold" => (8, new XColor(130, 130, 140), .5f), "fold" => (24, new XColor(255, 180, 80), 1.1f), "burst" or "burn" => (44, new XColor(255, 120, 60), 1.9f), _ => (0, XColor.White, 0f) };
        if (count == 0) return; var t = age / .75f; var seed = (int)(f.Marks % 100000);
        if (f.Mark == "perfect" && age < .14f) Spot(from, .9f * (1 - age / .2f), .5f * (1 - age / .2f), new(255, 250, 220, 150));
        for (var i = 0; i < count; i++)
        {
            var a = -MathF.PI * (.08f + .84f * Dice(seed, i, 1)); var speed = far * (.4f + .8f * Dice(seed, i, 2)); XPoint At(float s) => from + new XPoint(MathF.Cos(a) * speed * s, MathF.Sin(a) * speed * s + 1.1f * s * s);
            DrawLine(At(Math.Max(0, t - .07f)), At(t), .028f * (1 - t) + .008f, new XColor((int)colour.R, colour.G, colour.B, (int)(255 * (1 - t))));
        }
    }

    // ---------- Words and bars over the picture ----------
    private readonly record struct ForgeButton(PlayerHud.Box At, string? Order, string Text);
    private static List<ForgeButton> ForgeButtons(ForgeState f, GameWorldState world, int width)
    {
        if (world.CombatMode) return []; var hero = world.Actors[0]; if (Math.Abs(hero.X - f.X) > 5.5 || Math.Abs(hero.Z - f.Z) > 2) return []; var rows = new List<(string? Order, string Text)>(); const double h = 34; double w = Forging.Over(f) ? 460 : 310, wide = 0; var parts = new List<ForgeButton>();
        if (Forging.Over(f)) 
        {
            long Has(string id) => world.Bag.LongCount(b => b == id); var needs = SmithGoods.Needs(f.Parts); var enough = needs.All(b => Has(b.Id) >= b.Quantity); var rent = world.ForgeRent is > 0 and var coins ? $" · кузнецу {coins} зол." : "";
            rows.Add(("again", enough ? $"{(f.Stage == Forging.Empty ? "Положить заготовку" : "Новая заготовка")} · {string.Join(", ", needs.Select(b => $"{SmithGoods.Word(b.Id)} {b.Quantity}"))}{rent}" : $"Не хватает: {string.Join(", ", needs.Where(b => Has(b.Id) < b.Quantity).Select(b => $"{SmithGoods.Word(b.Id)} {Has(b.Id)} из {b.Quantity}"))}")); if (rows[0].Text.Length > 56) w = 630; if (f.SmithId is null) rows.Add((GameWorld.CheatForge, "Убрать кузницу"));
        }

        else if (f.Stage == Forging.Fits) return [new(new(width / 2.0 - w / 2, FitTop + FitRows * FitStep + PaintTall + 34, w, h), GameWorld.FitDone, "Забрать меч")];
        else if (f.Stage == Forging.Grinds) rows.Add(("finish", "Хватит точить"));
        else if (Forging.MayFold(f) && Forging.At(f, hero.X, hero.Z) == Forging.Anvil) rows.Add(("fold", $"Сложить ещё раз · треснет {Forging.FoldRisk(f) * 100:0}%"));
        // The thing, then its parts, are picked before the blank is laid in, a click to a part.
        if (Forging.Over(f))
        {
            var kinds = KindsIn(f); for (var i = 0; i < kinds.Count; i++) parts.Add(new(new(PartColumn(width, kinds.Count, i), SwordRow + 80, 206, 32), kinds[i].Kind, kinds[i].Part.Name.Length > 15 ? char.ToUpper(kinds[i].Part.Name[0]) + kinds[i].Part.Name[1..] : $"{kinds[i].Name}: {kinds[i].Part.Name}"));
            for (var i = 0; i < smithThings.Length; i++) parts.Add(new(new(width / 2.0 - 230 - 100, 62 + i * 29, 94, 27), GameWorld.ThingOrder + smithThings[i].Thing, smithThings[i].Name));
        }
        return [.. parts, .. rows.Select(r => new ForgeButton(Row(r.Order), r.Order, r.Text))];
        PlayerHud.Box Row(string? order) { var across = order == GameWorld.CheatForge ? 160 : w; if (wide == 0) wide = -rows.Sum(r => (r.Order == GameWorld.CheatForge ? 160 : w) + 8) / 2; var at = new PlayerHud.Box(width / 2.0 + wide + 4, Forging.Over(f) ? SwordRow + 154 : 168, across, h); wide += across + 8; return at; }
    }
    private static readonly (string Thing, string Name)[] smithThings = [("sword", "Меч"), (SmithArmour.Helm, "Шлем"), (SmithArmour.Body, "Доспех"), (SmithArmour.Shield, "Щит")];
    private static string ThingIn(ForgeState f) => SmithArmour.Find(f.Parts)?.Thing ?? "sword";
    private static double PartColumn(int width, int count, int i) => width / 2.0 - (count * 212 - 6) / 2.0 + i * 212;
    /// <summary>Under the button of each part that has a metal of its own: a square for each metal.</summary>
    private static IEnumerable<(PlayerHud.Box At, string Kind, SmithSwords.Metal Metal, long Needs)> MetalSquares(ForgeState f, int width)
    {
        var work = SmithArmour.Find(f.Parts); var kinds = KindsIn(f); (string, long)[] own = work is null ? [("blade", SmithSwords.IngotsOf(SmithSwords.Of(f.Parts).Blade)), ("guard", 1)] : [.. kinds.Take(work.Second ? 2 : 1).Select((k, i) => (k.Kind, work.Pieces[i].Ingots))];
        for (var k = 0; k < own.Length; k++) for (var i = 0; i < SmithSwords.Ores.Count; i++) yield return (new(PartColumn(width, kinds.Count, k) + i * 34.8, SwordRow + 118, 32, 28), own[k].Item1, SmithSwords.Ores[i], own[k].Item2);
    }
    private static PlayerInput? MetalOrderAt(GameWorldState world, int width, double x, double y)
    {
        if (world.Forge is not { } f || !Forging.Over(f) || world.CombatMode || Math.Abs(world.Actors[0].X - f.X) > 5.5 || Math.Abs(world.Actors[0].Z - f.Z) > 2) return null;
        foreach (var (at, kind, metal, _) in MetalSquares(f, width)) if (at.Has(x, y)) return new() { Type = "forgeDo", ChoiceId = $"metal-{kind}-{metal.Id}" };
        return null;
    }
    private void DrawMetals(ForgeState f, GameWorldState world, int width)
    {
        long Has(string id) => world.Bag.LongCount(b => b == id); var work = SmithArmour.Find(f.Parts); var made = work?.Made ?? SmithSwords.MadeOf(f.Parts); var kinds = KindsIn(f); string? told = null;
        foreach (var (at, kind, metal, needs) in MetalSquares(f, width))
        {
            var on = metal == (kind == kinds[0].Kind ? made.OfBlade : made.OfGuard); var over = at.Has(mouse.X, mouse.Y); var has = Has(metal.Ingot); var rgb = Convert.FromHexString(metal.Colour ?? "7d828c"); var tone = new XColor(rgb[0], rgb[1], rgb[2]);
            Plate(at, has >= needs ? tone : XColor.Lerp(tone, new(24, 21, 19), .5f), on ? new(255, 214, 110) : over ? new(228, 180, 84) : new(90, 78, 62), on ? 3 : 1);
            if (!over) continue; static string Holds(SmithSwords.Metal m) => m.Obeys > 0 ? $" · держит удар +{(SmithArmour.Holds(m, 0) - 1) * 100:0}…{(SmithArmour.Holds(m, 5) - 1) * 100:0}%, чем лучше ковка" : Share(SmithArmour.Holds(m, 0), "держит удар"); static string Share(double of, string name) => Math.Abs(of - 1) < .005 ? "" : $" · {name} {(of > 1 ? "+" : "−")}{Math.Abs(of - 1) * 100:0}%";
            told = $"{char.ToUpper(metal.Name[0])}{metal.Name[1..]} · нужно {needs}, у вас {has}" + (work is not null ? Holds(metal) : kind == "guard" ? Math.Abs(metal.Block) < .005 ? "" : $" · блок {(metal.Block > 0 ? "+" : "−")}{Math.Abs(metal.Block) * 100:0}%" : (metal.Obeys > 0 ? $" · урон +{(metal.Harm(0) - 1) * 100:0}…{(metal.Harm(5) - 1) * 100:0}%, чем лучше ковка" : Share(metal.Harm(0), "урон")) + Share(metal.Time, "время удара"));
        }
        // Under a part without a metal of its own: what it is made of.
        if (work is not null) for (var i = 1; i < kinds.Count; i++)
        {
            if (i == 1 && work.Second) continue; var piece = work.Pieces[i]; List<string> takes = []; if (piece.Ingots > 0) takes.Add($"{made.OfBlade.Name} {piece.Ingots}"); if (piece.Stuff is { } of) takes.Add($"{SmithGoods.Word(of)} {piece.StuffCount}"); if (takes.Count == 0) continue;
            var under = new PlayerHud.Box(PartColumn(width, kinds.Count, i), SwordRow + 118, 206, 28); Plate(under, new(24, 21, 19, 240), new(62, 54, 45), 1); Words(string.Join(", ", takes), 13, Middle(under), piece.Stuff is null || Has(piece.Stuff) >= piece.StuffCount ? new(215, 205, 190) : new(255, 150, 120));
        }
        var stuff = SmithSwords.StuffOf(SmithSwords.Of(f.Parts).Hilt); var hilt = new PlayerHud.Box(width / 2.0 - 315 + 424, SwordRow + 118, 206, 28); if (work is null) { Plate(hilt, new(24, 21, 19, 240), new(62, 54, 45), 1); Words($"{SmithGoods.Word(stuff)} 1 · у вас {Has(stuff)}", 13, Middle(hilt), Has(stuff) > 0 ? new(215, 205, 190) : new(255, 150, 120)); }
        if (told is null) return; var plate = new PlayerHud.Box(width / 2.0 - 315, SwordRow + 80, 630, 32); Plate(plate, new(24, 21, 19), new(228, 180, 84), 1); Words(told, 15, Middle(plate), XColor.White);
    }
    /// <summary>Where the picked sword is shown: under the words, over its three buttons.</summary>
    private const double SwordRow = 100;
    /// <summary>The module on the chibi of what is in work: its picture is shown here too.</summary>
    private static string LookIn(ForgeState f) => (SmithArmour.Find(f.Parts) is null ? SmithSwords.Prefix : SmithArmour.Prefix) + SmithGoods.PartsOf(f);
    /// <summary>The picked sword lying across the plate, point to the right; armour stands as it is worn.</summary>
    private bool DrawPickedSword(ForgeState f, XPoint middle, float whole, float wide)
    {
        if (play is not { } attachment || rig is not { } loaded || !loaded.Modules.TryGetValue(LookIn(f), out var sword) || RigTexture(attachment, sword.Atlas) is not { } picture) return false;
        if (Forging.Over(f)) fitSeen.Add(LookIn(f)); var cell = new Microsoft.Xna.Framework.Rectangle(sword.Rect[0], sword.Rect[1], sword.Rect[2], sword.Rect[3]);
        if (SmithArmour.Find(f.Parts) is not null) { batch!.Draw(picture, middle, cell, XColor.White, 0, new XPoint(cell.Width / 2f, cell.Height / 2f), Math.Min(whole / cell.Width, wide / cell.Height), SpriteEffects.None, 0); return true; }
        batch!.Draw(picture, middle, cell, XColor.White, MathF.PI / 2, new XPoint(cell.Width / 2f, cell.Height / 2f), Math.Min(whole / cell.Height, wide / cell.Width), SpriteEffects.None, 0); return true;
    }
    // ---------- The fitting: a slider for each row ----------
    private const int FitRows = 4; private const double FitTop = SwordRow + 176, FitStep = 38, FitWide = 580, FitTrack = 240, PaintStep = 32, PaintTall = 3 * PaintStep + 6;
    private static readonly (string Name, string Less, string More)[] fitRows = [("Длина", "короче", "длиннее"), ("Ширина", "уже", "шире"), ("Гарда, длина", "короче", "длиннее"), ("Гарда, ширина", "уже", "шире")];
    private static bool FitOpen(GameWorldState world) => world.Forge is { Stage: Forging.Fits } f && !world.CombatMode && Math.Abs(world.Actors[0].X - f.X) <= 5.5 && Math.Abs(world.Actors[0].Z - f.Z) <= 2;
    private static PlayerHud.Box FitPlate(int width) => new(width / 2.0 - FitWide / 2, 62, FitWide, FitTop + FitRows * FitStep + PaintTall + 80 - 62);
    /// <summary>The slider under a point; its whole row can be pressed, not only the knob.</summary>
    private static int FitRowAt(int width, double x, double y) => Math.Abs(x - width / 2.0) <= FitTrack / 2 + 30 && (int)Math.Floor((y - FitTop) / FitStep) is >= 0 and < FitRows and var row ? row : -1;
    /// <summary>The order that sets a slider where the pointer is; null when it stands there already.</summary>
    private static PlayerInput? FitOrderAt(ForgeState f, int width, double x, int row)
    {
        var (least, most) = SmithSwords.Fit.Range(row); var notch = least + (int)Math.Round(Math.Clamp((x - width / 2.0) / FitTrack + .5, 0, 1) * (most - least)); var fit = SmithSwords.FitOf(f.Parts); if (fit.Rows[row] == notch) return null;
        return new() { Type = "forgeDo", ChoiceId = GameWorld.FitOrder + fit.With(row, notch).Code };
    }
    private static readonly (string Order, string Name)[] paintRows = [("blade", "Клинок"), ("guard", "Гарда"), ("hilt", "Рукоять")];
    /// <summary>The squares of colour of one part: as painted first, then the smith's.</summary>
    private static IEnumerable<(PlayerHud.Box At, string? Colour, string Name)> Swatches(int width, int row)
    {
        var y = FitTop + FitRows * FitStep + row * PaintStep + 4; (string Name, string? Colour)[] all = [("как есть", null), .. (row == 2 ? SmithSwords.Windings : SmithSwords.Metals).Select(m => (m.Name, (string?)m.Colour))];
        for (var i = 0; i < all.Length; i++) yield return (new(width / 2.0 - FitTrack / 2 - 72 + i * 32, y, 26, 24), all[i].Colour, all[i].Name);
    }
    private static PlayerInput? PaintOrderAt(int width, double x, double y)
    {
        for (var row = 0; row < 3; row++) foreach (var (at, colour, _) in Swatches(width, row)) if (at.Has(x, y)) return new() { Type = "forgeDo", ChoiceId = $"{GameWorld.PaintOrder}{paintRows[row].Order}-{colour ?? "x"}" };
        return null;
    }
    private void DrawFitting(ForgeState f, int width)
    {
        double middle = width / 2.0; var fit = SmithSwords.FitOf(f.Parts); var at = fit.Rows; DrawFitted(f, new((float)middle, (float)SwordRow + 76), 540, 160);
        for (var row = 0; row < FitRows; row++)
        {
            var (least, most) = SmithSwords.Fit.Range(row); double On(int notch) => middle + ((notch - least) / (double)(most - least) - .5) * FitTrack;
            var y = FitTop + FitStep * (row + .5); var lit = fitRow == row || fitRow < 0 && FitRowAt(width, mouse.X, mouse.Y) == row; var words = new XColor(190, 180, 165);
            Words(fitRows[row].Name, 16, new((float)(middle - FitWide / 2 + 16), (float)y), XColor.White, true); Words(fitRows[row].Less, 14, new((float)(middle - FitTrack / 2 - 44), (float)y), words); Words(fitRows[row].More, 14, new((float)(middle + FitTrack / 2 + 48), (float)y), words);
            Fill(new(middle - FitTrack / 2, y - 3, FitTrack, 6), new(12, 11, 11, 230)); for (var n = least; n <= most; n++) Fill(new(On(n) - 1, y - 8, 2, 16), n == SmithSwords.Fit.Middle ? new(228, 180, 84) : new(110, 96, 78));
            Plate(new(On(at[row]) - 8, y - 12, 16, 24), lit ? new(228, 180, 84) : new(150, 118, 62), new(24, 21, 19), 1);
        }
        var paint = SmithSwords.PaintOf(f.Parts); string?[] worn = [paint.Blade, paint.Guard, paint.Hilt];
        for (var row = 0; row < 3; row++)
        {
            string? told = null; double line = FitTop + FitRows * FitStep + row * PaintStep + 16; Words(paintRows[row].Name, 16, new((float)(middle - FitWide / 2 + 16), (float)line), XColor.White, true);
            foreach (var (box, colour, name) in Swatches(width, row))
            {
                var on = worn[row] == colour; var over = box.Has(mouse.X, mouse.Y); if (over || on && told is null) told = name; var rgb = colour is null ? null : Convert.FromHexString(colour);
                Plate(box, rgb is null ? new(46, 42, 38) : new(rgb[0], rgb[1], rgb[2]), on ? new(255, 214, 110) : over ? new(228, 180, 84) : new(90, 78, 62), on ? 2 : 1); if (rgb is null) Words("×", 18, Middle(box), new(190, 180, 165));
            }
            if (told is not null) Words(told, 14, new((float)(middle + FitTrack / 2 + 106), (float)line), new(190, 180, 165));
        }
        // What it does to the blow, against the same sword left as it was: green for better, red for worse.
        if (SmithGoods.Find(SmithGoods.SwordOf(f.Quality, f.Parts))?.Attacks?[0] is not { } now || SmithGoods.Find(SmithGoods.SwordOf(f.Quality, SmithSwords.Fitted(f.Parts, SmithSwords.Fit.Plain)))?.Attacks?[0] is not { } plain) return;
        static double Time(AttackDefinition a) => (a.WindupMs + a.ActiveMs + a.RecoveryMs) / 1000; var i = 0;
        void Say(string text, double better) => Words(text, 15, new((float)(middle - FitWide / 2 + FitWide * (i++ + .5) / 4), (float)(FitTop + FitRows * FitStep + PaintTall + 14)), better > .0005 ? new(150, 220, 120) : better < -.0005 ? new(255, 130, 105) : XColor.White);
        Say($"Достаёт {now.Reach:0.0} м", now.Reach - plain.Reach); Say($"Урон {now.Damage:0.#}", now.Damage - plain.Damage); Say($"Удар {Time(now):0.00} с", Time(plain) - Time(now)); Say($"Блок {(fit.Block + SmithSwords.MadeOf(f.Parts).OfGuard.Block) * 100:0}%", fit.Block - SmithSwords.Fit.Plain.Block);
    }
    /// <summary>The sword of the fitting, point to the right: at one scale, so that what is pulled is seen to grow; only what would not fit the plate is shown smaller.</summary>
    private void DrawFitted(ForgeState f, XPoint middle, float whole, float wide)
    {
        if (play is not { } attachment || rig is not { } loaded || !loaded.Modules.TryGetValue(SmithSwords.Prefix + SmithSwords.Fitted(f.Parts, SmithSwords.FitOf(f.Parts) is var now ? new(Math.Max(4, now.Length), Math.Max(4, now.Width), 4) : default), out var most)) return;
        var id = SmithSwords.Prefix + SmithGoods.PartsOf(f); fitSeen.Add(id); if (loaded.Modules.TryGetValue(id, out var sword) && RigTexture(attachment, sword.Atlas) is { } picture) fitShown = id;
        else if (fitShown is null || !loaded.Modules.TryGetValue(fitShown, out sword) || RigTexture(attachment, sword.Atlas) is not { } last) return; else picture = last;
        const float joint = SmithSwords.Joint / (float)SmithSwords.Shrunk; var scale = Math.Min(whole / most.Rect[3], wide / most.Rect[2]); var guard = middle + new XPoint((-most.Rect[3] / 2f + most.Rect[1] + most.Rect[3] - joint) * scale, 0);
        var cell = new Microsoft.Xna.Framework.Rectangle(sword.Rect[0], sword.Rect[1], sword.Rect[2], sword.Rect[3]); batch!.Draw(picture, guard, cell, XColor.White, MathF.PI / 2, new XPoint(cell.Width / 2f, joint - cell.Y), scale, SpriteEffects.None, 0);
    }
    private static string ForgeHint(ForgeState f, string? at)
    {
        if (SmithArmour.Find(f.Parts) is not { } work) return SwordHint(f, at); var tier = Forging.TierAt(f.Quality);
        return f.Stage switch
        {
            Forging.Done => $"Готово: {Forging.Tier(f.Quality)}! Броня {SmithArmour.ArmourOf(work, tier):0.#}" + (work.Thing == SmithArmour.Shield ? $", блок {SmithArmour.BlockOf(work, tier) * 100:0}%" : ""), Forging.Scrap => f.Mark == "burn" ? "Металл сгорел. Брак" : "Заготовка треснула. Брак",
            Forging.Empty => "Выберите детали и металл, потом в горн", Forging.Grinds => at == Forging.Stone ? "Держите ЛКМ и ведите по кромке, не стойте" : f.Mark switch { "hard" => "Закалка что надо! Теперь к точилу", "brittle" => "Передержал: металл хрупкий. К точилу", _ => "Металл мягковат. К точилу" },
            _ when f.Dipped => "Отпустите, когда пар станет тонким, а металл тёмным", _ when at == Forging.Barrel && f.Heat <= Forging.Burns => "Нажмите и держите: заготовка в воду. Попытка одна",
            _ when f.Shape >= 1 && f.Heat is >= .5 and <= Forging.Burns && at == Forging.Anvil => "Форма готова: к бочке или рискнуть и сложить", _ => SwordHint(f, at)
        };
    }
    private static string SwordHint(ForgeState f, string? at) => f.Stage switch
    {
        Forging.Done => $"Готово: {Forging.Tier(f.Quality)}! Урон {Forging.Harm(f.Quality):0}", Forging.Scrap => f.Mark == "burn" ? "Металл сгорел. Брак" : "Клинок треснул. Брак", Forging.Fits => $"{char.ToUpper(Forging.Tier(f.Quality)[0])}{Forging.Tier(f.Quality)[1..]} клинок! Подгоните под свою руку", Forging.Empty => "Выберите меч и из чего он, потом в горн",
        Forging.Grinds => at == Forging.Stone ? "Держите ЛКМ и ведите по клинку, не стойте" : f.Mark switch { "hard" => "Закалка что надо! Теперь к точилу", "brittle" => "Передержал: клинок хрупкий. К точилу", _ => "Клинок мягковат. К точилу" },
        _ when f.Dipped => "Отпустите, когда пар станет тонким, а клинок тёмным", _ when f.Heat > Forging.Burns => "ГОРИТ! Уносите из горна!",
        _ when at == Forging.Hearth => f.Heat >= Forging.White ? "Белый жар: сила вдвое. К наковальне!" : f.Heat >= Forging.Hot ? "Жёлтый: можно ковать" : "Держите ЛКМ на горне: качайте меха",
        _ when at == Forging.Barrel => "Нажмите и держите: клинок в воду. Попытка одна",
        _ when f.Heat < Forging.Workable => "Остыл! Удар даст трещину. Верните в горн", _ when at != Forging.Anvil => "Щёлкните по наковальне",
        _ when f.Shape >= 1 => f.Heat >= .5 ? "Клинок вытянут: к бочке или рискнуть и сложить" : "Для закалки мало жара: сначала в горн", _ => "Бейте в точку, когда кольцо сойдётся"
    };
    private void DrawForgeWords(int width, int height, GameWorldState world, Matrix camera)
    {
        if (world.Forge is not { } f || world.CombatMode || Math.Abs(world.Actors[0].X - f.X) > 5.5 || Math.Abs(world.Actors[0].Z - f.Z) > 2) return;
        batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        var at = Forging.At(f, world.Actors[0].X, world.Actors[0].Z); double x = width / 2.0 - 230, y = 62; Plate(f.Stage == Forging.Fits ? FitPlate(width) : new(x, y, 460, Forging.Over(f) ? 36 + 78 : 98), new(24, 21, 19, f.Stage == Forging.Fits ? 250 : 225), new(120, 92, 48), 1);
        Words(ForgeHint(f, at), 16, new((float)(x + 230), (float)y + 17), f.Stage == Forging.Scrap || f.Heat > Forging.Burns ? new(255, 110, 90) : f.Stage is Forging.Done or Forging.Fits ? new(255, 214, 110) : XColor.White);
        void Bar(int row, string name, double share, XColor colour, params double[] ticks)
        {
            var box = new PlayerHud.Box(x + 92, y + 34 + row * 20, 352, 13); Words(name, 13, new((float)x + 12, (float)box.Y + 6), new(190, 180, 165), true); Fill(box, new(12, 11, 11, 230)); Fill(box with { Width = box.Width * Math.Clamp(share, 0, 1) }, colour);
            foreach (var tick in ticks) Fill(new(box.X + box.Width * tick - 1, box.Y, 2, box.Height), new(255, 255, 255, 120)); Frame(box, new(70, 60, 50), 1);
        }
        if (f.Stage == Forging.Fits) DrawFitting(f, width); else if (Forging.Over(f)) DrawPickedSword(f, new(width / 2f, (float)SwordRow + 36), 420, 72); else { if (f.Dipped) Bar(0, "Жар", f.Heat / Forging.MostHeat, Glow(f.Heat), Forging.TakeTo / Forging.MostHeat, Forging.TakeFrom / Forging.MostHeat); else Bar(0, "Жар", f.Heat / Forging.MostHeat, Glow(f.Heat), Forging.Workable / Forging.MostHeat, Forging.Hot / Forging.MostHeat, Forging.White / Forging.MostHeat, Forging.Burns / Forging.MostHeat);
        Bar(1, ThingIn(f) == "sword" ? "Клинок" : "Форма", f.Shape, new(150, 160, 176)); Bar(2, "Качество", f.Quality / 100, new(228, 180, 84), f.Stage == Forging.Works ? [Math.Min(1, Forging.Best(f) / 100)] : []); }
        foreach (var b in ForgeButtons(f, world, width)) { var lit = b.At.Has(mouse.X, mouse.Y); var picked = b.Order == GameWorld.ThingOrder + ThingIn(f); Plate(b.At, picked ? new(70, 54, 28, 245) : lit ? new(92, 68, 30, 245) : new(24, 21, 19, 240), picked ? new(255, 214, 110) : lit ? new(228, 180, 84) : new(120, 92, 48), 1); Words(b.Order is { } kind && PartsOnShelf(kind).Count > 0 ? $"{b.Text}  {(shelfKind == b.Order ? "▾" : "▸")}" : b.Text, b.Text.Length > 19 && b.At.Width < 220 || b.Text.Length > 80 ? 13 : b.Text.Length > 56 ? 14 : 15, Middle(b.At), b.Order == "fold" ? new(255, 190, 120) : XColor.White); }
        if (f.Stage != Forging.Fits) foreach (var s in Forging.Stations) if (s.Id != at) { var over = XPoint.Transform(new XPoint((float)(f.X + s.Dx + s.Aside), (float)f.Z + .72f), camera); Words(s.Name, 14, over, new(235, 225, 205)); }
        // What the blow was worth rises from the blade.
        var since = (float)(feelNow - markedAt); var said = f.Mark switch { "perfect" => f.Combo > 1 ? $"ЗВОН ×{f.Combo}" : "ЗВОН!", "good" => f.Combo > 1 ? $"×{f.Combo}" : "есть", "miss" => "мимо", "cold" => "ТРЕЩИНА", "blue" => "пережёг кромку", "early" => ThingIn(f) == "sword" ? "Рано: клинок ещё не вытянут" : "Рано: форма ещё не готова", "fold" => "Сложен! Металл лучше", _ => null };
        if (said is not null && since is >= 0 and < .8f)
        {
            var place = f.Mark == "blue" ? Forging.Stone : f.Mark == "early" ? Forging.Barrel : Forging.Anvil; var from = XPoint.Transform(new XPoint((float)(f.X + Forging.Stations.First(s => s.Id == place).Dx + (f.MarkAt - .5) * Forging.Long(f)), (float)f.Z - 1.1f), camera);
            Words(said, f.Mark == "perfect" ? 22 + Math.Min(14, f.Combo) : 18, from - new XPoint(0, since * 46), Faint(f.Mark is "perfect" or "fold" ? new(255, 226, 120) : f.Mark == "good" ? new(255, 190, 120) : new(255, 110, 90), Math.Min(1, (0.8f - since) * 3)));
        }
        if (Forging.Over(f)) { DrawMetals(f, world, width); DrawShelf(f, world, width, height); } batch.End();
    }
}
