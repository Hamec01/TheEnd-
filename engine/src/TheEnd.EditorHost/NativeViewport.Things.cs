using System.IO;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>Things the hero can use: their light under the cursor and their choices, a barrel over the head and in flight, splinters, words over heads.</summary>
public sealed partial class NativeViewport
{
    /// <summary>A usable thing: what it is, where it stands on the ground, and whether its picture has a base that is not lifted with it.</summary>
    private sealed record PlayThing(ThingRule Rule, string Name, double FootX, double FootZ, double Wide, bool OnBase);
    private ProjectDocument? playThingsOf; private Dictionary<string, PlayThing> playThings = [];
    private readonly Dictionary<string, MovedThing> thingStates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> smashedAt = [], crackedAt = [], chippedAt = [], flightSeen = [];
    private readonly Dictionary<string, (Texture2D Texture, XRectangle Part, float PerPixel)> thingPictures = [];
    private readonly Dictionary<string, Texture2D?> packPictures = [];
    private readonly Dictionary<string, (string[] Lines, double Born, double Lasts, bool Loud)> bubbles = [];
    private (string Id, XPoint At)? thingMenu; private bool throwing; private double jailedAt = double.NegativeInfinity; private string jailWords = "";
    private const float OverHead = 1.95f;

    private void ClearThings()
    {
        wasSitting = null; seatTurned = double.NegativeInfinity;
        thingMenu = null; heapMenu = null; throwing = false; jailedAt = double.NegativeInfinity; smashedAt.Clear(); crackedAt.Clear(); chippedAt.Clear(); struckAt.Clear(); flightSeen.Clear(); bubbles.Clear(); thingPictures.Clear(); thingStates.Clear(); playThingsOf = null;
    }
    private void DisposeThings() { foreach (var picture in packPictures.Values) picture?.Dispose(); packPictures.Clear(); thingPictures.Clear(); }
    private Dictionary<string, PlayThing> PlayThings(ProjectDocument project)
    {
        if (ReferenceEquals(playThingsOf, project)) return playThings;
        playThingsOf = project; playThings = []; var prefabs = project.Prefabs.ToDictionary(p => p.Id, StringComparer.Ordinal);
        foreach (var p in project.Placements)
        {
            if (p.Kind == "npc" || p.Overrides?.Pouch is not null) continue;
            var components = ProjectPresentation.ResolveComponents(p, p.PrefabId is { } id ? prefabs.GetValueOrDefault(id) : null); var library = NightLights.LibraryId(project, p, components);
            if (components.Physics is not { Solid: true } physics || Things.Of(library) is not { } rule) continue;
            var (x, z) = WorldLaw.FootprintCenter(p.Kind, p.X, p.Z, p.Height, physics, p.Rotation, p.FlipX == true);
            playThings[p.Id] = new(rule, p.Name ?? rule.Name, x, z, p.Width, library!.EndsWith("rain_barrel", StringComparison.Ordinal));
        }
        return playThings;
    }
    private XPoint FootOf(string id, PlayThing thing) { var (dx, dz) = MovedBy(id); return new((float)(thing.FootX + dx), (float)(thing.FootZ + dz)); }

    /// <summary>What the rules said since the last frame: a crack, a crash, a word.</summary>
    private void ThingEvent(GameEvent e)
    {
        switch (e.Kind)
        {
            case "smash" when e.TargetId is { } id: smashedAt[id] = feelNow; feel.Jolt(feelNow, .05); PlaySound("smash", Near(e)); break;
            case "crack" when e.TargetId is { } id: crackedAt[id] = feelNow; feel.Jolt(feelNow, .02); PlaySound("crack", Near(e)); break;
            case "look": Bubble(GameWorld.PlayerId, e.Text, false); break;
            case "shout" when e.SourceId is { } who: Bubble(who, e.Text, true); PlaySound("notice", .8); break;
            case "say" when e.SourceId is { } speaker: Bubble(speaker, e.Text, false); break;
            case "jail": jailedAt = feelNow; jailWords = e.Text; PlaySound("slam", .9); break;
        }
    }
    private double Near(GameEvent e) => playWorld is { } w && e.X is { } x && e.Z is { } z ? Math.Clamp(1.1 - Math.Sqrt(Math.Pow(w.Actors[0].X - x, 2) + Math.Pow(w.Actors[0].Z - z, 2)) / 30, .15, 1) : 1;
    private void Bubble(string who, string text, bool loud, double? seconds = null)
    {
        var lines = new List<string>(); var line = "";
        foreach (var word in text.Split(' ')) { if (line.Length > 0 && line.Length + word.Length > 38) { lines.Add(line); line = word; } else line = line.Length == 0 ? word : line + " " + word; }
        if (line.Length > 0) lines.Add(line); bubbles[who] = ([.. lines], feelNow, seconds ?? 2 + text.Length / 20.0, loud);
    }
    private void DrawBubbles(Matrix camera, GameWorldState world)
    {
        foreach (var gone in bubbles.Where(b => feelNow - b.Value.Born > b.Value.Lasts).Select(b => b.Key).ToList()) bubbles.Remove(gone);
        if (bubbles.Count == 0) return;
        batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        foreach (var (who, said) in bubbles)
        {
            if (world.Actors.Find(a => a.Id == who) is not { Action: not "dead" } actor) continue;
            var top = XPoint.Transform(new XPoint((float)actor.X, (float)actor.Z - (who == GameWorld.PlayerId && world.Carrying is not null ? 3.9f : 2.75f)), camera); var age = feelNow - said.Born;
            var shown = (float)Math.Clamp(Math.Min(age / .12, (said.Lasts - age) / .35), 0, 1); double w = said.Lines.Max(l => l.Length) * 8.1 + 26, h = said.Lines.Length * 20 + 12;
            var plate = new PlayerHud.Box(top.X - w / 2, top.Y - h - 8, w, h); Plate(plate, Faint(new(24, 21, 19), .9f * shown), Faint(said.Loud ? new(226, 92, 58) : new(150, 116, 62), shown), 1);
            for (var i = 0; i < 7; i++) Fill(new(top.X - 7 + i, top.Y - 8 + i, 14 - 2 * i, 1), Faint(said.Loud ? new(226, 92, 58) : new(150, 116, 62), shown));
            for (var i = 0; i < said.Lines.Length; i++) Words(said.Lines[i], 15, new(top.X, (float)plate.Y + 16 + i * 20), Faint(said.Loud ? new(255, 222, 196) : new(244, 232, 206), shown));
        }
        batch.End();
    }
    private void DrawCustody(int width, int height)
    {
        var age = feelNow - jailedAt; if (age > 3.8) return;
        var dark = (float)Math.Clamp((3.8 - age) / 1.2, 0, 1); batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        batch.Draw(whitePixel!, new XRectangle(0, 0, width, height), Faint(new(8, 7, 8), dark));
        for (var i = 0; i < 9; i++) batch.Draw(whitePixel!, new XRectangle(width * (i * 2 + 1) / 18 - 7, 0, 14, height), Faint(new(38, 36, 38), dark * .8f));
        Words(jailWords, 24, new(width / 2f, height / 2f), Faint(new(244, 226, 186), dark)); batch.End();
    }

    // ---------- Under the cursor ----------
    private bool Usable(string id) => thingStates.GetValueOrDefault(id) is not { } now || now.Broken != true && now.Flight is null && playWorld?.Carrying?.Id != id;
    private string? ThingAt(ProjectDocument project, XPoint at)
    {
        if (drawList is null || playWorld?.Carrying is not null) return null;
        string? found = null; var front = double.NegativeInfinity;
        foreach (var (id, thing) in PlayThings(project))
        {
            var foot = FootOf(id, thing); if (Math.Abs(foot.X - at.X) > 6 || Math.Abs(foot.Y - at.Y) > 7 || foot.Y <= front || playWorld?.CombatMode == true && thing.Rule.Health <= 0 || !Usable(id) || spriteById.GetValueOrDefault(id) is not { } sprite) continue;
            var (mx, mz) = MovedBy(id); if (Hit(sprite with { X = sprite.X + mx, Z = sprite.Z + mz }, at)) (found, front) = (id, foot.Y);
        }
        return found;
    }
    private string? hoveredThing;
    private void ReadThingUnderMouse(ProjectDocument project, GameWorldState world, Matrix camera, int width, int height)
    {
        hoveredThing = thingMenu?.Id; if (hoveredThing is not null && !Usable(hoveredThing)) { thingMenu = null; hoveredThing = null; }
        if (hoveredThing is not null || guarding || charging || throwing || passage is not null || aimingSlot is not null || PlayerHud.Covers(PlayerHud.For(width, height), mouse.X, mouse.Y)) return;
        var at = ScreenToWorld(mouse, camera); if (FigureAt(world, at, hostileOnly: false) is null) hoveredThing = ThingAt(project, at);
    }
    private List<(PlayerHud.Box Box, string? Order, string Text)> ThingMenuRows(ProjectDocument project, GameWorldState world, int width, int height)
    {
        if (thingMenu is not { } menu || !PlayThings(project).TryGetValue(menu.Id, out var thing)) return [];
        var rows = new List<(string? Order, string Text)>(); var strength = HeroRules.Value(world.SpentPoints, null, HeroRules.Strength);
        if (thing.Rule.Water) rows.Add(("drinkThing", "Попить")); if (thing.Rule.Board) rows.Add(("readThing", "Читать")); if (thing.Rule.Bed) rows.Add(("sleepThing", "Лечь спать")); if (thing.Rule.Seat) rows.Add(("sitThing", "Сесть")); rows.Add(("lookThing", "Посмотреть"));
        if (thing.Rule.Strength > 0) rows.Add(strength >= thing.Rule.Strength ? ("liftThing", "Взять") : (null, $"Взять — нужна сила {thing.Rule.Strength}"));
        if (thing.Rule.Health > 0) rows.Add(("smashThing", "Сломать"));
        double w = rows.Max(r => r.Text.Length) > 14 ? 236 : 178; const double h = 34; double x = Math.Clamp(menu.At.X - w / 2, 4, Math.Max(4, width - w - 4)), y = Math.Clamp(menu.At.Y + 10, 34, Math.Max(34, height - h * rows.Count - 8));
        return [.. rows.Select((r, i) => (new PlayerHud.Box(x, y + h * i, w, h), r.Order, r.Text))];
    }
    /// <summary>The click while the choices are open: takes one or puts them away.</summary>
    private bool ThingMenuClick(ProjectDocument project, GameWorldState world, XPoint point, int width, int height, Action<PlayerInput> send)
    {
        if (thingMenu is not { } menu) return false;
        var row = ThingMenuRows(project, world, width, height).Find(r => r.Box.Has(point.X, point.Y)); if (row.Text is not null && row.Order is null) return true;
        thingMenu = null; if (row.Order == "smashThing" && !world.CombatMode) send(new() { Type = "toggleCombat" }); // the weapon comes out for it
        if (row.Order is not null) send(new() { Type = row.Order, TargetId = menu.Id }); return true;
    }
    private void DrawThingWords(int width, int height, ProjectDocument project, GameWorldState world, Matrix camera)
    {
        batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        if (hoveredThing is { } id && PlayThings(project).TryGetValue(id, out var thing))
        {
            if (thingMenu is not null)
            {
                var rows = ThingMenuRows(project, world, width, height); var head = rows[0].Box with { Y = rows[0].Box.Y - 28, Height = 28 };
                Plate(head, new(24, 21, 19, 240), new(120, 92, 48), 1); Words(thing.Name.Length > 24 ? thing.Name[..23] + "…" : thing.Name, 14, Middle(head), new(228, 180, 84));
                foreach (var row in rows)
                {
                    var lit = row.Order is not null && row.Box.Has(mouse.X, mouse.Y); Plate(row.Box, lit ? new(92, 68, 30, 245) : new(24, 21, 19, 240), lit ? new(228, 180, 84) : new(120, 92, 48), 1);
                    Words(row.Text, 15, Middle(row.Box), row.Order is null ? new(150, 140, 126) : XColor.White);
                }
            }
            else Words(world.CombatMode ? thing.Name + " · ломать" : thing.Name, 15, mouse + new XPoint(0, -22), XColor.White);
        }
        foreach (var (hurt, now) in thingStates)
        {
            if (now.Harm is not > 0 || !Usable(hurt) || !PlayThings(project).TryGetValue(hurt, out var worn) || feelNow - crackedAt.GetValueOrDefault(hurt, -99) > 5 && hurt != hoveredThing) continue;
            var over = XPoint.Transform(FootOf(hurt, worn) + new XPoint(0, .22f), camera); var bar = new PlayerHud.Box(over.X - 34, over.Y, 68, 7);
            Fill(bar, new(12, 11, 11, 220)); Fill(bar with { Width = 68 * (1 - now.Harm.Value / worn.Rule.Health) }, new(206, 140, 62)); Frame(bar, new(8, 7, 7), 1);
        }
        if (world.Carrying is not null)
        {
            const string hint = "ЛКМ — бросить, держать — дальше   ·   X — поставить"; var at = new PlayerHud.Box(width / 2.0 - 215, height - 150, 430, 28); Plate(at, new(24, 21, 19, 215), new(120, 92, 48), 1); Words(hint, 14, Middle(at), new(240, 226, 196));
        }
        batch.End();
    }
    /// <summary>The thing under the cursor drawn once more as light: it brightens, whatever its shape.</summary>
    private void DrawThingGlow(string id, DrawSprite sprite, bool armed)
    {
        if (id != hoveredThing) return;
        void Mode(BlendState blend) { batch!.End(); batch.Begin(SpriteSortMode.Deferred, blend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, transformMatrix: playMatrix); }
        Mode(BlendState.Additive); var before = spriteAlpha; spriteAlpha = .3f + .08f * MathF.Sin((float)feelNow * 5); oneSprite[0] = armed ? sprite with { Tint = "#ff8a5c" } : sprite with { Tint = "#ffdf9a" }; DrawSprites(oneSprite); spriteAlpha = before; Mode(BlendState.NonPremultiplied);
    }

    // ---------- Pictures ----------
    private Texture2D? PackPicture(string name)
    {
        if (packPictures.TryGetValue(name, out var ready)) return ready;
        try { using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "asset-packs", File.Exists(Path.Combine(AppContext.BaseDirectory, "asset-packs", "matter-fire-v1", name + ".png")) ? "matter-fire-v1" : "interiors-v1", name + ".png")); ready = Texture2D.FromStream(device, file); }
        catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException) { }
        return packPictures[name] = ready;
    }
    private (Texture2D Texture, XRectangle Part, float PerPixel)? ThingPicture(string id, PlayThing thing)
    {
        // The rain barrel stands on stones with a bucket beside: in the hands it is a plain one.
        if (thing.OnBase) return PackPicture("barrel") is { } plain ? (plain, new XRectangle(4, 4, 186, 248), 1.45f / 248) : null;
        if (thingPictures.TryGetValue(id, out var known) && !known.Texture.IsDisposed) return known;
        if (spriteById.GetValueOrDefault(id) is not { } sprite || !textures.TryGetValue(sprite.TextureId, out var texture)) return null;
        return thingPictures[id] = (texture, FindOpaqueBounds(texture, new(0, 0, texture.Width, texture.Height)), (float)sprite.Height / texture.Height);
    }
    private void DrawThingAt(string id, PlayThing thing, XPoint foot, float angle = 0)
    {
        if (ThingPicture(id, thing) is not { } p) return;
        var half = new XPoint(p.Part.Width / 2f, p.Part.Height / 2f); batch!.Draw(p.Texture, foot - new XPoint(0, half.Y * p.PerPixel), p.Part, XColor.White, angle, half, p.PerPixel, SpriteEffects.None, 0);
    }
    /// <summary>A thing not drawn by its own sprite now. True when the sprite is to be left out.</summary>
    private bool DrawThingApart(ProjectDocument project, GameWorldState world, string id)
    {
        if (thingStates.GetValueOrDefault(id) is not { } now || !PlayThings(project).TryGetValue(id, out var thing)) return false;
        if (now.Broken == true || now.Flight is not null || world.Carrying?.Id == id) return true;
        if (now.Lifted != true || !thing.OnBase) return false;
        DrawThingAt(id, thing, FootOf(id, thing) + new XPoint(0, .2f)); return true;
    }
    private XPoint Shaken(string id) { var age = feelNow - crackedAt.GetValueOrDefault(id, -99); return age is < 0 or > .28 ? XPoint.Zero : new XPoint(MathF.Sin((float)age * 75) * .07f * (1 - (float)age / .28f), 0); }

    // ---------- In the hands and in the air ----------
    private (Hands Hands, XColor Tint)? raisedHands;
    private void DrawCarried(ProjectDocument project, GameWorldState world, ActorState hero)
    {
        if (world.Carrying is not { } load || !PlayThings(project).TryGetValue(load.Id, out var thing) || ThingPicture(load.Id, thing) is not { } p) return;
        var feet = new XPoint((float)hero.X, (float)hero.Z); var bob = hero.Moving ? MathF.Abs(MathF.Sin((float)feelNow * 9)) * .05f : 0; var back = throwing ? (float)Math.Clamp((load.Charge ?? 0) / GameWorld.ThrowGathers, 0, 1) : 0;
        var side = DrawnLeft(hero) ? -1 : 1; var under = feet - new XPoint(side * back * .3f, OverHead + bob - back * .08f); DrawThingAt(load.Id, thing, under, -side * back * .35f);
        if (raisedHands is not { } raised) return;
        var apart = Math.Clamp(p.Part.Width * p.PerPixel * .42f, .25f, .62f);
        foreach (var hand in (ReadOnlySpan<int>)[-1, 1]) DrawHand(raised.Hands with { Chest = feet + new XPoint(hand * .42f, -1.1f) }, Grip, under + new XPoint(hand * apart, -.12f), raised.Tint, second: hand < 0);
    }
    private void DrawThrowAim(ProjectDocument project, GameWorldState world, XPoint cursor, float px)
    {
        if (!throwing || world.Carrying is not { } load || !PlayThings(project).TryGetValue(load.Id, out var thing)) return;
        var hero = world.Actors[0]; var from = new XPoint((float)hero.X, (float)hero.Z); var way = cursor - from; way = way.LengthSquared() < .01f ? new((float)hero.FacingX, (float)hero.FacingZ) : XPoint.Normalize(way);
        var far = (float)GameWorld.ThrowRange(load.Charge ?? 0, GameWorld.SpareOf(HeroRules.Value(world.SpentPoints, null, HeroRules.Strength), thing.Rule.Strength)); var full = (load.Charge ?? 0) >= GameWorld.ThrowGathers;
        var colour = full ? new XColor(255, 196, 60) : new XColor(255, 226, 170); var to = from + way * far;
        for (var i = 1; i < 14; i++) { var t = i / 14f; batch!.Draw(circle!, XPoint.Lerp(from, to, t) - new XPoint(0, Arc(t, far)), null, Faint(colour, .25f + .6f * t), 0, new XPoint(CircleSize / 2f), new XPoint(.1f / CircleSize), SpriteEffects.None, 0); }
        DrawRing(to, .55f, Math.Max(px * 2.5f, .05f), Faint(colour, .95f)); DrawRing(to, .3f, Math.Max(px * 1.5f, .03f), Faint(colour, .6f));
    }
    private static float Arc(float share, float far) => OverHead * (1 - share * share) + 4 * (.35f + far * .08f) * share * (1 - share);
    private void DrawFlying(ProjectDocument project)
    {
        foreach (var (id, now) in thingStates)
        {
            if (now.Flight is not { } flight || !PlayThings(project).TryGetValue(id, out var thing)) { flightSeen.Remove(id); continue; }
            // Its clock runs on between the steps of the rules.
            if (!flightSeen.TryGetValue(id, out var begun)) flightSeen[id] = begun = feelNow - flight.Time;
            var share = (float)Math.Clamp((feelNow - begun) / Math.Max(.05, flight.Seconds), 0, 1); XPoint from = new((float)flight.FromX, (float)flight.FromZ), to = new((float)flight.ToX, (float)flight.ToZ); var at = XPoint.Lerp(from, to, share); var far = (to - from).Length();
            batch!.Draw(circle!, at, null, Faint(XColor.Black, .32f), 0, new XPoint(CircleSize / 2f), new XPoint(.9f, .4f) / CircleSize, SpriteEffects.None, 0);
            DrawThingAt(id, thing, at - new XPoint(0, Arc(share, far)), share * (2.5f + far * .45f) * (to.X < from.X ? -1 : 1));
        }
    }

    // ---------- To pieces ----------
    private const double ShardsFly = .75;
    private static float Dice(int seed, int i, int k) { unchecked { var h = (uint)(seed * 374761393 + i * 668265263 + k * 2147483647); h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xFFFF) / 65535f; } }
    private static int SeedOf(string id) { unchecked { var h = 17; foreach (var c in id) h = h * 31 + c; return h; } }
    /// <summary>What is left of broken things: under everybody's feet. Splinters still flying are drawn over the figures.</summary>
    private void DrawPieces(ProjectDocument project, bool air, Func<double, double, double, bool> visible)
    {
        foreach (var (id, now) in thingStates)
        {
            if (!PlayThings(project).TryGetValue(id, out var thing)) continue;
            var foot = FootOf(id, thing); if (!visible(foot.X, foot.Y, 4)) continue;
            if (air && feelNow - chippedAt.GetValueOrDefault(id, -99) is var chipped and < .5) Shards(id, thing, foot, chipped, 3, SeedOf(id) + (int)(chippedAt[id] * 60), true, .4f);
            if (now.Broken != true) { if (air && feelNow - crackedAt.GetValueOrDefault(id, -99) is var chips and < .5) Shards(id, thing, foot, chips, 5, SeedOf(id) + (int)(crackedAt[id] * 60), true, .5f); continue; }
            if (now.Gathered == true) continue; // In the carpenter's hands.
            if (!air && now.Mended is { } work && ThingPicture(id, thing) is { } whole)
            {
                // It grows from the ground up as it is put together.
                var rows = Math.Max(1, (int)(whole.Part.Height * Math.Clamp(work / GameWorld.MendSeconds(thing.Rule.Health, 0, true), .05, 1))); var part = new XRectangle(whole.Part.X, whole.Part.Bottom - rows, whole.Part.Width, rows);
                batch!.Draw(whole.Texture, foot + new XPoint(0, .2f), part, XColor.White, 0, new XPoint(part.Width / 2f, rows), whole.PerPixel, SpriteEffects.None, 0);
            }
            var age = smashedAt.TryGetValue(id, out var born) ? feelNow - born : 99;
            if (!air && thing.Rule.Pieces is { } left && PackPicture(left) is { } picture)
            {
                var grown = (float)Math.Clamp(age / .12, .3, 1); var size = (float)Math.Clamp(thing.OnBase ? 1.45 : thing.Wide * 1.15, .5, 3) / picture.Width;
                batch!.Draw(picture, foot + new XPoint(0, .25f), null, XColor.White, 0, new XPoint(picture.Width / 2f, picture.Height - 6), new XPoint(size, size * grown), SpriteEffects.None, 0);
            }
            if (air && age < .5) { DrawFx("step_dust", age, foot + new XPoint(-.3f, .15f), 0, 1.7f); DrawFx("step_dust", age, foot + new XPoint(.35f, .1f), 0, 1.5f); }
            Shards(id, thing, foot, age, thing.Rule.Pieces is null ? 34 : 18, SeedOf(id), air, thing.Rule.Pieces is null ? 1 : .8f);
        }
    }
    private void Shards(string id, PlayThing thing, XPoint foot, double age, int many, int seed, bool air, float strength)
    {
        if (air != age < ShardsFly || ThingPicture(id, thing) is not { } p) return;
        float wide = p.Part.Width * p.PerPixel, tall = p.Part.Height * p.PerPixel, t = (float)Math.Clamp(age / ShardsFly, 0, 1);
        for (var i = 0; i < many; i++)
        {
            // A sliver out of the thing's own picture: it has its colour and its grain.
            float u = .2f + .6f * Dice(seed, i, 0), v = .2f + .6f * Dice(seed, i, 1), length = .16f + .2f * Dice(seed, i, 2), thin = .035f + .05f * Dice(seed, i, 3);
            var lying = Dice(seed, i, 4) < .4f; int w = Math.Max(2, (int)((lying ? length * .7f : thin) * p.Part.Width)), h = Math.Max(2, (int)((lying ? thin : length) * p.Part.Height)); if (Math.Max(w, h) * p.PerPixel is var metres and > .75f) { w = (int)(w * .75f / metres); h = (int)(h * .75f / metres); }
            var part = XRectangle.Intersect(new(p.Part.X + (int)(u * p.Part.Width) - w / 2, p.Part.Y + (int)(v * p.Part.Height) - h / 2, Math.Max(2, w), Math.Max(2, h)), p.Part);
            var turn = Dice(seed, i, 5) * MathF.Tau; var reach = (.35f + 1.25f * Dice(seed, i, 6)) * strength * (.6f + wide * .25f); var start = foot + new XPoint((u - .5f) * wide, 0); var end = foot + new XPoint(MathF.Cos(turn) * reach, MathF.Sin(turn) * reach * .6f + .1f);
            // Quick at first, then it slides to a stop; the height is a throw with one small bounce.
            var gone = 1 - (1 - t) * (1 - t); var up = (1 - v) * tall * (1 - t) * (1 - t) + 4 * (.4f + .9f * Dice(seed, i, 7)) * strength * t * (1 - t); var at = XPoint.Lerp(start, end, gone) - new XPoint(0, Math.Max(0, up));
            batch!.Draw(p.Texture, at, part, air ? XColor.White : new XColor(214, 206, 196), Dice(seed, i, 8) * MathF.Tau + (1 - t) * (Dice(seed, i, 9) - .5f) * 14, new XPoint(part.Width / 2f, part.Height / 2f), p.PerPixel, SpriteEffects.None, 0);
        }
    }

    // ---------- On the bench ----------
    /// <summary>Where the one who sits is drawn, and the depth of the seat under them.</summary>
    private (ActorState Hero, double Depth)? Seated(GameWorldState world)
    {
        // Sitting down and getting up is a movement of the figure: the place under them is already the shown one.
        // Getting up, the hero is before the seat until they are off it.
        if (SeatSpot(world) is not { } spot) return feelNow - seatTurned < SeatSeconds ? (world.Actors[0], Math.Max(world.Actors[0].Z, seatDepth)) : null;
        seatDepth = spot.Depth;
        return (world.Actors[0] with { FacingX = spot.Hero.FacingX, FacingZ = 0, Moving = false, Gesture = spot.Hero.Gesture }, spot.Depth);
    }
    private const double SeatSeconds = .42;
    private bool? wasSitting; private double seatTurned = double.NegativeInfinity, seatDepth; private (double X, double Z) seatFrom, heroShown;
    /// <summary>The rules put the hero on the seat and back at once; here they go over in a small hop, and the camera with them.</summary>
    private GameWorldState GlideSeat(GameWorldState world)
    {
        var hero = world.Actors[0]; var spot = SeatSpot(world); var sits = spot is not null; var (x, z) = spot is { } on ? (on.Hero.X, on.Hero.Z) : (hero.X, hero.Z);
        if (wasSitting is { } before && before != sits) { seatFrom = heroShown; seatTurned = feelNow; }
        wasSitting = sits; var share = Math.Clamp((feelNow - seatTurned) / SeatSeconds, 0, 1);
        if (share < 1 && hero.Action != "dead" && passage is null && Math.Abs(seatFrom.X - x) + Math.Abs(seatFrom.Z - z) < 6)
        {
            var eased = share * share * (3 - 2 * share); x = seatFrom.X + (x - seatFrom.X) * eased; z = seatFrom.Z + (z - seatFrom.Z) * eased;
        }
        else if (!sits) { heroShown = (hero.X, hero.Z); return world; }
        heroShown = (x, z); return world with { Actors = [hero with { X = x, Z = z }, .. world.Actors.Skip(1)] };
    }
    /// <summary>How high the figure is in that hop, metres.</summary>
    private float SeatHop() { var share = (feelNow - seatTurned) / SeatSeconds; return share is > 0 and < 1 ? .22f * MathF.Sin((float)share * MathF.PI) : 0; }
    private (ActorState Hero, double Depth)? SeatSpot(GameWorldState world)
    {
        if (world.Sitting is not { } seat || spriteById.GetValueOrDefault(seat.Id) is not { } sprite) return null;
        var (mx, mz) = MovedBy(seat.Id); var pivot = PlacementPivot(sprite);
        if (BedUnder(world) is not null) { double top = sprite.Z + mz - pivot.Y * sprite.Height; return (world.Actors[0] with { X = sprite.X + mx + (.5 - pivot.X) * sprite.Width, Z = top + sprite.Height * PillowShare + 1.45, FacingX = 1, FacingZ = 0, Moving = false, Gesture = SleepsInBed }, WorldLaw.SortZ(sprite.Kind, sprite.Z + mz, sprite.Height) + .001); }
        var flip = sprite.FlipX == true; var u = flip ? .54 : .46;
        double x = sprite.X + mx + (u - pivot.X) * sprite.Width, z = sprite.Z + mz + (.7 - pivot.Y) * sprite.Height;
        return (world.Actors[0] with { X = x, Z = z, FacingX = flip ? 1 : -1, FacingZ = 0, Moving = false }, WorldLaw.SortZ(sprite.Kind, sprite.Z + mz, sprite.Height) + .001);
    }
}
