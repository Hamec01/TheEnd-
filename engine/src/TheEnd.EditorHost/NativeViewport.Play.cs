using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace TheEnd.EditorHost;

/// <summary>
/// Play mode: draws the live C# world and turns mouse/keyboard into player commands.
/// The viewport never decides a hit; it only shows what <see cref="PackageSessions"/> reports.
/// Controls (LoL-like): RMB move/attack/talk, hold a skill's button (Q W E R A S D F) to aim and release to cast, Z weapon, X stop.
/// </summary>
public sealed partial class NativeViewport
{
    private sealed record PlayAttachment(string SessionId, PackageSessions Sessions, ContentPackage Package, ComposerPackLibrary? Library)
    {
        /// <summary>With the rooms of its towers, as the rules have it.</summary>
        public ProjectDocument Project => Goods.Known(WallTops.Housed(Package.Project));
    }
    /// <summary>Drawn side per actor. Presentation state: not part of saves or rules.</summary>
    private readonly Dictionary<string, bool> drawnLeft = []; private readonly Dictionary<string, double> turnedAt = [];
    /// <summary>One of the people who has just turned does not turn back at once: going round a corner is not trembling. Seconds.</summary>
    private const double TurnsAgain = .3;
    private bool DrawnLeft(ActorState actor)
    {
        // During a blow the figure looks where the blow goes, even when it steps another way.
        // In a whirl it turns with the weapon: there is no front view, so it looks to the side the blade is on.
        var facingX = WhirlSide(actor) ?? (actor.Action is "windup" or "active" or "recovery" ? actor.AttackFacingX ?? actor.FacingX : actor.FacingX);
        var left = TheEnd.Runtime.Gameplay.VisualFacing.IsLeft(drawnLeft.GetValueOrDefault(actor.Id), facingX);
        if (drawnLeft.TryGetValue(actor.Id, out var was) && was != left)
        {
            if (actor.Id != GameWorld.PlayerId && actor.Action == "idle" && feelNow >= turnedAt.GetValueOrDefault(actor.Id) && feelNow - turnedAt.GetValueOrDefault(actor.Id, -9) < TurnsAgain) return was;
            turnedAt[actor.Id] = feelNow;
        }
        drawnLeft[actor.Id] = left;
        return left;
    }
    private PlayAttachment? play;
    private GameWorldState? playWorld; private HashSet<string> playGathered = [];
    private double playViewMeters = 18;
    private XPoint mouse;
    private int? aimingSlot;
    /// <summary>The enemy the player picked with a click: marked under its feet so it is plain whom the hero is fighting.</summary>
    private string? chosenTargetId;
    /// <summary>The left button is down with the weapon out: the guard is up and follows the cursor.</summary>
    private bool guarding;
    /// <summary>The right button is down on an enemy: the blow it began stays raised until the button is let go.</summary>
    private bool charging;
    private readonly Dictionary<string, (Texture2D Texture, LibraryEntry Entry)> vfx = [];
    private readonly HashSet<string> vfxLoading = [];
    private readonly DateTime playStarted = DateTime.UtcNow;
    public event Action<string>? PlayMessage;
    public bool Playing => play is not null;

    public void AttachPlay(string sessionId, PackageSessions sessions, ContentPackage package, ComposerPackLibrary? library)
    {
        SilenceGame();
        motion.Clear(); feel.Clear(); cues.Clear(); openBefore = null; sprinting = sneaking = hopHeld = false; leapKey = null; barDrag = null; PickedSkill = null; craters.Clear(); gaits.Clear(); SearchedBody = null; playWorld = actualWorld = null; passage = null; doorMenu = null; doorReply = null; ClearThings(); PlayFirst(true); play = new(sessionId, sessions, package, library); aimingSlot = null; chosenTargetId = null; guarding = charging = false; renderDirty = true; drawnLeft.Clear(); lastEvent = null; StartBeat();
        if (child != IntPtr.Zero) SetFocus(child);
    }
    /// <summary>What is shown between the steps of the rules.</summary>
    private readonly TheEnd.Runtime.Gameplay.MotionView motion = new();
    /// <summary>
    /// While a game goes on it comes before programs working in the background (a build, a render), and rubbish is collected without long stops.
    /// </summary>
    private static void PlayFirst(bool on)
    {
        try { using var me = System.Diagnostics.Process.GetCurrentProcess(); me.PriorityClass = on ? System.Diagnostics.ProcessPriorityClass.AboveNormal : System.Diagnostics.ProcessPriorityClass.Normal; }
        catch (System.ComponentModel.Win32Exception) { } // Not allowed on this machine: the game goes on as an ordinary program.
        System.Runtime.GCSettings.LatencyMode = on ? System.Runtime.GCLatencyMode.SustainedLowLatency : System.Runtime.GCLatencyMode.Interactive;
    }
    public void DetachPlay() { if (play is not null) PlayFirst(false); StopBeat(); play = null; SilenceGame(); aimingSlot = null; renderDirty = true; PlayDetached?.Invoke(); }
    /// <summary>The game ended, for whatever reason. May come from inside a frame.</summary>
    public event Action? PlayDetached;
    /// <summary>Esc outside aiming: the player wants out.</summary>
    public event Action? PlayExitRequested;
    /// <summary>Tab: the player wants the game panel.</summary>
    public event Action? PlayPanelRequested;
    public void FocusMap() { if (child != IntPtr.Zero) SetFocus(child); }

    /// <summary>Events new since the last frame, oldest first. Hits are left out: they would drown what the player must read.</summary>
    public event Action<string, string>? PlayEvent;
    private GameEvent? lastEvent;
    private void ReportEvents(GameWorldState world)
    {
        var log = world.Log;
        var start = lastEvent is null ? log.Count : log.FindLastIndex(e => e == lastEvent) + 1;
        HearHammers(world); HearField(world);
        for (var i = start; i < log.Count; i++) if (log[i].Kind is "knock" or "locked") { PlaySound(log[i].Kind, .75); doorReply = (log[i].Text, TheEnd.EditorBridge.FoundationClock.Now); } else if (i >= 0) ThingEvent(log[i]);
        for (var i = start; i < log.Count; i++) if (log[i].Kind is not ("hit" or "look" or "shout" or "say" or "smash") && log[i].Text.Length > 0) PlayEvent?.Invoke(log[i].Kind, log[i].Text);
        if (log.Count > 0) lastEvent = log[^1];
        if (play is { } attachment) PlayState?.Invoke(world, attachment.Project);
    }
    /// <summary>Every frame's state of the game, for what must be answered on the whole window (conversation, event, quest offer).</summary>
    public event Action<GameWorldState, ProjectDocument>? PlayState;

    /// <summary>Pixels for a metre in a room: whole if it fits or almost does. With the eye far away outside it is only brought a little closer.</summary>
    internal static double RoomScale(double fits, double outside) => fits < outside * .78 ? outside : Math.Min(fits, outside * 1.6);
    private Matrix PlayCamera(int width, int height, ActorState hero)
    {
        var scale = (float)(height / playViewMeters);
        if (play is { } running && Rooms.Around(running.Project, hero.X, hero.Z) is { } room)
        {
            // A room that fits is shown whole and still, a little closer than the world; in a larger one the camera goes along as far as the walls.
            // Its lower wall, where the way out is, stands above the panels.
            var (left, top, right, bottom) = Rooms.Box(room); var taken = PlayerHud.BottomTakes(width, height); var fits = Math.Min(width / (right - left), (height - taken) / (bottom - top));
            // One that is only a little too large is shown from a little farther.
            scale = (float)RoomScale(fits, scale); bottom += taken / scale;
            double Centre(double at, double from, double to, double pixels) => to - from <= pixels / scale + .01 ? (from + to) / 2 : Math.Clamp(at, from + pixels / scale / 2, to - pixels / scale / 2);
            var middle = new XPoint((float)Centre(hero.X, left, right, width), (float)Centre(hero.Z + taken / scale / 2, top, bottom, height));
            // At the smithy of the house the eye comes nearer, as it does at one in the open.
            if (forgeNear > 0) { scale += (Math.Max(scale, height / ForgeView) - scale) * forgeNear; middle = XPoint.Lerp(middle, new(forgeEye, (float)hero.Z - .35f), forgeNear); }
            return Closer(width, height, scale, middle);
        }
        // At the smithy the eye comes nearer: the blade has to be aimed at.
        scale += (Math.Max(scale, height / ForgeView) - scale) * forgeNear;
        return Closer(width, height, scale, new((float)hero.X + (forgeEye - (float)hero.X) * forgeNear, (float)hero.Z - .35f * forgeNear));
    }

    private const int LeftShift = 0xA0;
    private const int LeftCtrl = 0xA2, Space = 0x20;
    private bool sprinting, sneaking, hopHeld;
    /// <summary>The hero runs while the left Shift is down, sneaks while the left Ctrl is, and the map has the keyboard. Asked every frame: a key let go in another window sends nothing here.</summary>
    private void AskSprint(PlayAttachment attachment)
    {
        bool Down(int key) => GetFocus() == Handle && (GetAsyncKeyState(key) & 0x8000) != 0;
        void Say(string order) { try { attachment.Sessions.Order(attachment.SessionId, new() { Type = order }); } catch (Exception error) when (error is InvalidDataException or KeyNotFoundException) { } }
        if (Down(LeftShift) != sprinting) Say((sprinting = !sprinting) ? "sprint" : "unsprint");
        if (Down(LeftCtrl) != sneaking) Say((sneaking = !sneaking) ? "sneak" : "unsneak");
        if (hopHeld && !Down(Space)) hopHeld = false;
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetFocus();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

    private void RenderPlay(int width, int height)
    {
        var attachment = play!; AskSprint(attachment); AskLeap(attachment);
        GameWorldState? world;
        PaceBegin();
        try { world = attachment.Sessions.FrameAt(attachment.SessionId) is { } frame ? motion.Show(frame.World, frame.Due, TheEnd.EditorBridge.FoundationClock.Now, frame.Late) : null; }
        catch (Exception error) when (error is KeyNotFoundException or InvalidDataException) { world = null; }
        if (world is null) { DetachPlay(); PlayMessage?.Invoke("Сессия Play завершена."); return; }
        world = Lifted(world);
        ReportEvents(world); feelNow = TheEnd.EditorBridge.FoundationClock.Now; feel.Read(world, feelNow); ReadSounds(world, attachment.Project);
        playWorld = world = GlideSeat(ThroughDoors(world, attachment.Project, feelNow));
        var hero = world.Actors[0]; var room = Rooms.Around(attachment.Project, hero.X, hero.Z);
        var (shakenX, shakenZ) = feel.ShakeAt(feelNow);
        LookAtSpeaker(world); ComeToForge(world);
        // Clicks go by the still camera (PlayCamera); only the picture shakes.
        var camera = Matrix.CreateTranslation((float)shakenX, (float)shakenZ, 0) * PassageCamera(PlayCamera(width, height, hero), width, height); paceHero = (hero.X, hero.Z); PaceEnd(0);
        var px = (float)(1 / camera.M11);
        if (drawList is not null) EnsureTextures();
        UploadRigBands(); PrepareFeel(); PrepareHands(); PrepareBeasts(attachment.Project); PrepareHorse(world); PreparePortraits(attachment, world);
        double viewWidth = width * .5 / camera.M11, viewHeight = height * .5 / camera.M11;
        var lit = room is not null ? Rooms.Box(room) : (Left: hero.X - viewWidth, Top: hero.Z - viewHeight, Right: hero.X + viewWidth, Bottom: hero.Z + viewHeight);
        ReadMoved(world); ReadThingUnderMouse(attachment.Project, world, camera, width, height); PrepareShadows(world, attachment, camera, width, height, room is not null); PrepareLight(world, attachment.Project, camera, width, height, lit.Left, lit.Top, lit.Right, lit.Bottom, room); PrepareHud(width, height, camera, attachment, world, hero);
        if (room is not null) device!.Clear(new XColor(14, 11, 10));
        batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, transformMatrix: camera);
        var space = attachment.Project.Spaces[0];
        if (room is not null) { DrawRoom(room); if (room.Id.StartsWith(WallTops.TowerRoom, StringComparison.Ordinal) && PlayDoors(attachment.Project).ContainsKey(WallTops.TowerDoor + room.Id[WallTops.TowerRoom.Length..])) WallSprite("tower_ladder", room.X + room.Width / 2 - .552, room.Z + .25 - 3.031, 1.104, 3.031); DrawSprites(belowTerrain.Concat(ground).Where(s => Rooms.Holds(room, s.X, s.Z))); }
        else batch.Draw(whitePixel!, XPoint.Zero, null, new XColor(47, 66, 59), 0, XPoint.Zero, new XPoint((float)space.Width, (float)space.Depth), SpriteEffects.None, 0);
        if (drawList is not null && room is null)
        {
            DrawSprites(belowTerrain);
            DrawTerrain(false, camera, width, height);
            batch.End(); PaceEnd(1); DrawWater(camera, width, height); DrawFalls(camera, width, height); PaceEnd(2);
            batch.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, transformMatrix: camera);
            DrawSprites(ground); DrawBeds(world, hero.X - viewWidth, hero.Z - viewHeight, hero.X + viewWidth, hero.Z + viewHeight);
        }
        else wheatRows.Clear();
        if (room is null && (world.Rain > 0 || world.Wetness > 0))
        {
            PrepareRain(attachment.Project);
            DrawPuddles(world, hero.X - viewWidth, hero.Z - viewHeight, hero.X + viewWidth, hero.Z + viewHeight);
            DrawDrops(world, hero.X - viewWidth, hero.Z - viewHeight, hero.X + viewWidth, hero.Z + viewHeight, false);
        }
        if (room is null) DrawDrift(hero.X - viewWidth, hero.Z - viewHeight, hero.X + viewWidth, hero.Z + viewHeight, world.Rain ?? 0);
        if (world.Arena is { } arena) DrawRing(new((float)arena.CenterX, (float)arena.CenterZ), (float)arena.Radius, Math.Max(px * 3, .06f), new XColor(230, 170, 70, 220));
        if (sunShadows.Ready)
        {
            batch.End(); sunShadows.Lay(batch, width, height);
            batch.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, transformMatrix: camera);
        }
        playMatrix = camera; DrawSpots(); DrawCraters(world, attachment.Project); foreach (var fallen in world.Effects) if (OnGround(fallen)) DrawArrow(fallen);
        // On a wall the marks lie on the wall, so they are drawn after it.
        if (hero.Up is null) Marks();
        void Marks()
        {
            // Telegraphs under the actors: the player must see enemy attacks coming.
            foreach (var actor in world.Actors.Where(a => a.Action == "windup" && (ShowsZones || a.Id == world.PlayerId))) DrawTelegraph(actor, attachment.Project, world.Actors[0].Id == actor.Id);
            DrawFireGround(world);
            foreach (var effect in world.Effects.Where(e => e.Kind == "area" && (ShowsZones || e.OwnerId == world.PlayerId))) DrawAreaWarning(effect, attachment.Project, px);
            if (hero.Order == "move" && hero.OrderX is { } ox && hero.OrderZ is { } oz) DrawRing(OrderMark(attachment.Project, hero, ox, oz), .35f, Math.Max(px * 2, .03f), new XColor(120, 220, 140, 200));
            if (aimingSlot is { } slot && SkillFor(attachment.Project, world, slot) is { } aimed) DrawAim(hero, aimed, ScreenToWorld(mouse, camera));
            DrawTargets(world, ScreenToWorld(mouse, camera), px);
        }
        DrawQuestMarkers(world, px);
        // Static scenery and actors sorted by depth (Z) so characters pass behind trees and houses. Only what the camera can see:
        // a village of thousands of objects costs what is on screen, not what is in the world.
        var halfWidth = width * .5 / camera.M11 + PlayMargin; var halfHeight = height * .5 / camera.M11 + PlayMargin;
        bool Visible(double x, double z, double size) => room is not null ? Rooms.Holds(room, x, z) : Math.Abs(x - hero.X) <= halfWidth + size && Math.Abs(z - hero.Z) <= halfHeight + size;
        DrawPieces(attachment.Project, false, Visible); var seated = Seated(world);
        var actorPlacements = world.Actors.Select(a => a.PlacementId).OfType<string>().ToHashSet(StringComparer.Ordinal);
        playDrawables.Clear(); GatherFronts(room is not null || drawList is null ? [] : drawList.Sprites.Where(s => housesOf != drawList || housesHere.Contains(s.Id) && Visible(s.X, s.Z, Math.Max(s.Width, s.Height))));
        // Who stands before a slanting wall comes after the house.
        double Raised(double x, double z, double depth) => fronts.Count == 0 ? depth : HouseFront.Raise(fronts, x, z, depth);
        if (drawList is not null)
            for (var i = 0; i < drawList.Sprites.Count; i++)
            {
                var sprite = drawList.Sprites[i];
                if (sprite.Layer < 0 || sprite.Kind == "spawn" || IsAuthorPouch(attachment, sprite.Id)) continue;
                // What stands on a table goes with it, and is gone when the table is broken.
                if (restingBy.TryGetValue(sprite.Id, out var bearer) && !Usable(bearer)) continue;
                var (mx, mz) = MovedBy(bearer ?? sprite.Id);
                if (actorPlacements.Contains(sprite.Id) || !Visible(sprite.X + mx, sprite.Z + mz, Math.Max(sprite.Width, sprite.Height))) continue;
                var foot = WorldLaw.SortZ(sprite.Kind, sprite.Z + mz, sprite.Height); playDrawables.Add((restingOn.TryGetValue(sprite.Id, out var under) ? HouseFront.With(fronts, under + mz) : Raised(sprite.X + mx, foot, foot), i, false));
            }
        var trees = room is null ? VisibleCovers(camera, width, height) : []; var seen = Seen(camera, width, height);
        ReadPicked(world); plantsSeen = trees;
        // A gathered flower or mushroom is gone; a bush stays, only its berries are.
        if (world.GatheredPlants.Count != playGathered.Count) playGathered = [.. world.GatheredPlants];
        for (var i = 0; i < trees.Count; i++) if ((pickedNow.Count == 0 || trees[i].Plant.Yield != "mushrooms" || LeftOn(trees[i].Id, Goods.Mushrooms, world) > 0) && (playGathered.Count == 0 || trees[i].Plant.Yield is not ("flowers" or "mushrooms") || !playGathered.Contains(trees[i].Id))) playDrawables.Add((trees[i].Plant.Mountain ? trees[i].Z : Raised(trees[i].X, trees[i].Z, trees[i].Z), ~i, false));
        for (var i = 0; i < world.Actors.Count; i++) if (i == 0 || Visible(world.Actors[i].X, world.Actors[i].Z, 3)) playDrawables.Add((i == 0 && passage is { } going && (going.In ? going.Behind(feelNow) : !going.Behind(feelNow) && going.Door?.Step is not null) ? double.MaxValue : i == 0 && seated is { } rests ? rests.Depth : DepthOf(world.Actors[i]), i, true)); // in the doorway the hero is before the house
        // Pouches come after the actors in the same numbering.
        for (var i = 0; i < world.GroundPouches.Count; i++) if (Visible(world.GroundPouches[i].X, world.GroundPouches[i].Z, 1)) playDrawables.Add((Raised(world.GroundPouches[i].X, world.GroundPouches[i].Z, DepthAmong(trees, world.GroundPouches[i].X, world.GroundPouches[i].Z + (world.GroundPouches[i].BodyId is null ? 0 : .05))), world.Actors.Count + i, true));
        // Then the horse, when nobody is on it.
        var steed = world.Actors.Count + world.GroundPouches.Count; if (world.Horse is { Mounted: false } waits && Visible(waits.X, waits.Z, 3)) playDrawables.Add((Raised(waits.X, waits.Z, DepthAmong(trees, waits.X, waits.Z)), steed, true));
        // Stakes of the walls are numbered after the objects.
        var things = drawList?.Sprites.Count ?? 0; var stakes = room is null ? Walls.Pieces(attachment.Project.Walls, hero.X - halfWidth, hero.Z - halfHeight, hero.X + halfWidth, hero.Z + halfHeight) : [];
        for (var i = 0; i < stakes.Count; i++) playDrawables.Add((stakes[i].Z, things + i, false));
        // Then the rows of wheat and the stacks of sheaves.
        var wheat = things + stakes.Count; var stacks = wheat + wheatRows.Count;
        for (var i = 0; i < wheatRows.Count; i++) playDrawables.Add((WheatZ(wheatRows[i]), wheat + i, false));
        for (var i = 0; i < world.YardStacks.Count; i++) if (Visible(world.YardStacks[i].X, world.YardStacks[i].Z, 2)) playDrawables.Add((Raised(world.YardStacks[i].X, world.YardStacks[i].Z, world.YardStacks[i].Z), stacks + i, false));
        double DepthOf(ActorState a) => a.Up is null ? Raised(a.X, a.Z, DepthAmong(trees, a.X, a.Z)) : RaisedDepth(TopsOf(attachment.Project), a);
        ReadPouchUnderMouse(world, camera, width, height);
        var heroDepth = DepthOf(hero); stoneCamera = camera; castleView = (world, new((float)hero.X, (float)hero.Z - .9f), hero.Up is null, heroDepth);
        GatherForge(world, Visible); // in a house too: the smithy of a smith is a room
        playDrawables.Sort((x, y) => x.Z.CompareTo(y.Z));
        if (!ReferenceEquals(playCharactersOf, attachment.Project)) { playCharactersOf = attachment.Project; playCharacters = attachment.Project.Characters.GroupBy(c => c.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal); }
        double now = (DateTime.UtcNow - playStarted).TotalSeconds, storm = world.Rain ?? 0; PaceEnd(3);
        if (room is null) { DrawBlown(hero.X - halfWidth, hero.Z - halfHeight, hero.X + halfWidth, hero.Z + halfHeight, storm, hero.Z, false); DrawMist(hero.X - halfWidth, hero.Z - halfHeight, hero.X + halfWidth, hero.Z + halfHeight, hero.Z, false); }
        BeginVeils();
        foreach (var (_, index, isActor) in playDrawables)
        {
            if (isActor || index < things) StoneDone();
            if (isActor && index == steed) DrawHorse(world.Horse!, world.Horse!.X, world.Horse.Z, false, hero);
            else if (isActor && index >= world.Actors.Count) DrawPouch(world.GroundPouches[index - world.Actors.Count], px);
            else if (isActor) { var figure = index == 0 && seated is { } rests ? rests.Hero : world.Actors[index]; if (index == 0 && SeatHop() is > 0 and var hop) figure = figure with { Z = figure.Z - hop }; if (index == 0 && world.Horse is { Mounted: true } ridden) { DrawHorse(ridden, figure.X, figure.Z, true, figure); figure = InSaddle(figure); } DrawActor(figure, attachment.Project, px, index == 0); if (index == 0) DrawReins(); if (index == 0) DrawBlanket(world); if (index == 0) DrawCarried(attachment.Project, world, world.Actors[0]); }
            else if (index == ForgeHearth) DrawHearth(world.Forge!, world);
            else if (index == ForgeThings) DrawForgeThings(world.Forge!, world);
            else if (index == ForgeShelf) DrawSmithShelf(world.Forge!, world);
            else if (index < 0) DrawCover(trees[~index], seen, trees[~index].Z > heroDepth && Hides(trees[~index], hero.X, hero.Z) ? .45f : 1, WindLaw.Bends(trees[~index].Plant.LibraryId) ? WindLaw.Lean(trees[~index].X, trees[~index].Z, now, storm) : 0);
            else if (index >= stacks) DrawStack(world.YardStacks[index - stacks], world);
            else if (index >= wheat) DrawWheat(wheatRows[index - wheat], now);
            else if (index >= things) DrawStake(stakes[index - things]);
            else
            {
                var sprite = drawList!.Sprites[index]; if (DrawThingApart(attachment.Project, world, sprite.Id)) continue;
                var bears = restingBy.GetValueOrDefault(sprite.Id) ?? sprite.Id; var (mx, mz) = MovedBy(bears); mx += Shaken(bears).X;
                oneSprite[0] = mx == 0 && mz == 0 ? sprite : sprite with { X = sprite.X + mx, Z = sprite.Z + mz }; bending = InWind(sprite, attachment.Project, now, storm); spriteAlpha = Veil(oneSprite[0], world); lastDrawn = null; DrawSprites(oneSprite); DrawDoor(sprite.Id, sprite.TextureId, attachment.Project, spriteAlpha); spriteAlpha = 1; bending = null; DrawThingGlow(sprite.Id, oneSprite[0], world.CombatMode);
                DrawSmoke(oneSprite[0], attachment.Project); DrawFlame(sprite.Id); DrawApples(oneSprite[0], attachment.Project, world);
            }
        }
        StoneDone(); if (hero.Up is not null) Marks();
        if (room is null) { DrawBlown(hero.X - halfWidth, hero.Z - halfHeight, hero.X + halfWidth, hero.Z + halfHeight, storm, hero.Z, true); DrawMist(hero.X - halfWidth, hero.Z - halfHeight, hero.X + halfWidth, hero.Z + halfHeight, hero.Z, true); }
        foreach (var draw in wieldedLater) draw(); wieldedLater.Clear();
        DrawPieces(attachment.Project, true, Visible); DrawFlying(attachment.Project); DrawThrowAim(attachment.Project, world, ScreenToWorld(mouse, camera), px);
        DrawFires(world); DrawFlyingHands(world); DrawHealCast(hero, attachment.Project); DrawForge(world, px); DrawFeel(); DrawDoorHover(attachment.Project, room, ScreenToWorld(mouse, camera), px);
        foreach (var effect in world.Effects.Where(e => e.Kind != "area")) DrawEffect(effect, attachment.Project);
        if (CombatDebug) DrawCombatDebug(world, attachment.Project, px);
        if (room is null && world.Rain > 0) DrawDrops(world, hero.X - viewWidth, hero.Z - viewHeight, hero.X + viewWidth, hero.Z + viewHeight, true);
        batch.End(); PaceEnd(4);
        DrawLight(camera, width, height); DrawSpotlight(camera, width, height);
        DrawCalls(camera, world); DrawPassage(width, height, HourOf(world)); DrawDoorWords(width, height, attachment.Project, room, ScreenToWorld(mouse, camera));
        DrawForgeWords(width, height, world, camera); DrawThingWords(width, height, attachment.Project, world, camera); DrawHeapWords(width, height, world, ScreenToWorld(mouse, camera)); DrawHorseWords(world, camera); DrawBarnArrow(camera, width, height, attachment.Project, world); DrawBubbles(camera, world);
        DrawArmed(camera, width, height, world); DrawGuide(camera, attachment.Project, world, (float)PlayerHud.For(width, height).Scale); DrawQuestSigns(camera, attachment.Project, world, (float)PlayerHud.For(width, height).Scale); DrawPanels(width, height, camera, attachment, world, hero); DrawTargetCard(width, height, attachment, world, room is null); DrawCustody(width, height); DrawWaiting(width, height, world); PaceEnd(5);
    }

    /// <summary>Metres beyond the screen edge still drawn: tall trees and houses whose foot is off screen still show their top.</summary>
    private const double PlayMargin = 6;
    private readonly List<(double Z, int Index, bool Actor)> playDrawables = [];
    private readonly DrawSprite[] oneSprite = new DrawSprite[1];
    private ProjectDocument? playCharactersOf;
    private Dictionary<string, CharacterDefinition> playCharacters = [];

    private void DrawQuestMarkers(GameWorldState world, float px)
    {
        foreach (var m in world.QuestMarkers)
        {
            if (m.Kind == "quest_offer") continue; // its sign hangs over the head: DrawQuestSigns
            var pos = new XPoint((float)m.X, (float)m.Z);
            if (m.Kind == "objective_area")
            {
                var rad = (float)Math.Max(2.0, m.Radius);
                batch!.Draw(circle!, pos, null, new XColor(245, 200, 75, 45), 0, new XPoint(CircleSize / 2f), new XPoint(rad * 2f / CircleSize), SpriteEffects.None, 0);
                DrawRing(pos, rad, Math.Max(px * 2, .05f), new XColor(245, 200, 75, 190));
            }
            else
            {
                DrawRing(pos, .75f, Math.Max(px * 2.5f, .05f), new XColor(90, 230, 255, 230));
                batch!.Draw(circle!, pos, null, new XColor(90, 230, 255, 160), 0, new XPoint(CircleSize / 2f), new XPoint(.4f / CircleSize), SpriteEffects.None, 0);
            }
        }
    }

    private static SkillDefinition? SkillFor(ProjectDocument project, GameWorldState world, int slot) => SkillRules.At(project, world, slot);
    private static XPoint ScreenToWorld(XPoint screen, Matrix camera) => XPoint.Transform(screen, Matrix.Invert(camera));

    private void DrawActor(ActorState actor, ProjectDocument project, float px, bool isHero)
    {
        var position = new XPoint((float)actor.X, (float)actor.Z);
        var placementSprite = actor.PlacementId is { } pid ? spriteById.GetValueOrDefault(pid)
            : actor.CharacterId is { } definition ? definitionSprite.GetValueOrDefault(definition) : null;
        var textureId = (actor.CharacterId is { } characterId ? actorTextureOf.GetValueOrDefault(characterId) : null) ?? placementSprite?.TextureId;
        var dead = actor.Action == "dead";
        var tint = dead ? new XColor(90, 90, 90, 140) : actor.Action == "windup" && !isHero && ShowsZones ? new XColor(255, 200, 200) : XColor.White;
        var height = (float)(placementSprite?.Height ?? 2); var width = (float)(placementSprite?.Width ?? 2);
        var character = actor.CharacterId is { } known && ReferenceEquals(playCharactersOf, project) ? playCharacters.GetValueOrDefault(known) : project.Characters.FirstOrDefault(c => c.Id == actor.CharacterId);
        if (character?.Rises is not null && DrawSkeleton(actor, position)) return;
        if (DrawRemains(actor, character, position)) return;
        if (dead) tint = Rotten(tint, actor);
        if (Beasts.BeastOf(character?.MotionSet) is { } beast && DrawBeast(beast, actor, character!, project, position)) height = (float)Beasts.TallOf(beast) * (actor.Growth is { } grown && grown < 1 ? BeastSize(actor) : 1);
        else if (character is not null && LookIdOf(actor, character) is { } lookId && (LeapOf(actor, project) is { } leaps ? DrawLeaping(actor, leaps, () => DrawRig(lookId, actor, character, project, position)) : actor.Down == true ? DrawFallen(actor, () => DrawRig(lookId, actor, character, project, position)) : isHero && mounted is null && BendOf(actor) is { } bend ? DrawBent(actor, bend, () => DrawRig(lookId, actor, character, project, position)) : DrawRig(lookId, actor, character, project, position))) height = 2.3f;
        else if (character?.MotionSet is not null && ChibiRig.LookOf(character.MotionSet) is null && DrawMotion(actor, character, project, position)) height = 2.1f;
        else if (textureId is not null && textures.TryGetValue(textureId, out var texture))
        {
            var pivot = new XPoint((float)(placementSprite?.PivotX ?? .5), (float)(placementSprite?.PivotY ?? .92));
            if (placementSprite is null) width = height * texture.Width / Math.Max(1, texture.Height);
            batch!.Draw(texture, position, null, tint, dead ? MathHelper.PiOver2 * .9f : 0, new XPoint(pivot.X * texture.Width, pivot.Y * texture.Height),
                new XPoint(width / texture.Width, height / texture.Height), DrawnLeft(actor) ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        }
        else
        {
            // Token until the character has Composer art: team colour, facing wedge.
            var color = actor.Team switch { "player" => new XColor(80, 160, 255), "hostile" => new XColor(220, 70, 70), "ally" => new XColor(90, 200, 120), _ => new XColor(220, 200, 120) };
            if (dead) color = Rotten(new XColor(90, 90, 90, 160), actor);
            batch!.Draw(circle!, position, null, color, 0, new XPoint(CircleSize / 2f), new XPoint(.9f / CircleSize), SpriteEffects.None, 0);
            DrawLine(position, position + new XPoint((float)actor.FacingX, (float)actor.FacingZ) * .7f, Math.Max(px * 3, .08f), XColor.White);
            height = 1.2f;
        }
        DrawWetActor(actor, height);
        if (isHero && playWorld?.ActiveDialogue is null) DrawRing(mounted?.Feet ?? position, mounted is null ? .55f : .8f, Math.Max(px * 2, .03f) * (playWorld?.CombatMode == true ? 1.7f : 1), playWorld?.CombatMode == true ? new XColor(255, 116, 56, 235) : new XColor(120, 200, 255, 200));
        if (dead || actor.Team == "neutral" && actor.Hp >= actor.MaxHp || playWorld?.ActiveDialogue is not null && actor.Hp >= actor.MaxHp) return;
        var barWidth = 1.2f; var barTop = position + new XPoint(-barWidth / 2, -height - .35f); var barHeight = Math.Max(px * 5, .1f);
        batch!.Draw(whitePixel!, barTop, null, new XColor(20, 20, 20, 200), 0, XPoint.Zero, new XPoint(barWidth, barHeight), SpriteEffects.None, 0);
        var fill = (float)Math.Clamp(actor.Hp / actor.MaxHp, 0, 1);
        batch.Draw(whitePixel!, barTop, null, actor.Team == "hostile" ? new XColor(220, 60, 60) : new XColor(90, 210, 110), 0, XPoint.Zero, new XPoint(barWidth * fill, barHeight), SpriteEffects.None, 0);
    }

    private readonly Dictionary<string, (string Clip, DateTime Started, double Hp, DateTime HitAt)> motionState = [];
    /// <summary>Composer motion sheet chosen by C# state: idle / walk / attack / skill / hit / death.</summary>
    private (string Clip, DateTime Started) ChooseClip(ActorState actor, CharacterDefinition character, ProjectDocument project, DateTime now, string attackClip)
    {
        var previous = motionState.TryGetValue(actor.Id, out var known) ? known : (Clip: "", Started: now, Hp: actor.Hp, HitAt: DateTime.MinValue);
        var hitAt = actor.Hp < previous.Hp - .01 - (actor.BleedDamage ?? 0) ? now : previous.HitAt;
        var skillShape = actor.CastSkillId is { } skill ? project.Skills.FirstOrDefault(x => x.Id == skill)?.Shape : null;
        var clip = actor.Action == "dead" ? actor.Gesture == GameWorld.Hanged ? "idle" : "death"
            : actor.Action is "windup" or "active" or "recovery" ? skillShape switch { SkillBlow.Spin => actor.Moving ? "run" : "idle", GameWorld.Leap or GameWorld.Slam or SkillRules.Bash => "idle", "area" or GameWorld.Heal => "rally_shout", "cone" or "dash" => "slash_combo", _ => attackClip }
            : (now - hitAt).TotalSeconds < .35 ? "hit"
            : !actor.Moving ? TavernMotion.Is(actor.Gesture) ? "sit" : actor.Gesture ?? "idle" : (actor.Id == GameWorld.PlayerId ? playWorld?.Sprinting == true : character.MoveSpeed >= 4.5) ? "run" : "walk";
        // Attacks restart with every new action ID so each swing plays from its first frame.
        var key = clip + (actor.Action is "windup" or "active" or "recovery" ? ":" + actor.ActionId : "");
        // A body seen for the first time has been dead for its ActionTime already: a corpse left at a respawn lies still instead of falling again.
        var started = previous.Clip == key ? previous.Started : clip == "death" ? now - TimeSpan.FromSeconds(Math.Min(600, actor.ActionTime)) : now;
        motionState[actor.Id] = (key, started, actor.Hp, hitAt);
        return (clip, started);
    }
    private bool DrawMotion(ActorState actor, CharacterDefinition character, ProjectDocument project, XPoint position)
    {
        var now = DateTime.UtcNow;
        var (clip, started) = ChooseClip(actor, character, project, now, "sword_attack");
        // A clip still loading falls back to idle instead of flashing the placeholder token.
        var set = character.MotionSet!; var wanted = ComposerPackLibrary.MotionEntryId(set, clip);
        if ((LibraryTexture(wanted) ?? LibraryTexture(ComposerPackLibrary.MotionEntryId(set, "idle"))) is not { } sheet || !clipMeta.TryGetValue(VisualKey(sheet.Entry.Id), out var meta)) return false;
        if (sheet.Entry.Id != wanted) { clip = "idle"; started = now; }
        var entry = sheet.Entry; var frames = meta.Frames.Length;
        var elapsed = (now - started).TotalSeconds * (entry.Fps ?? 24);
        // Skill/attack clips are long; compress them to the gameplay action so the swing lands with the hit.
        if (clip is "sword_attack" or "slash_combo" or "rally_shout") elapsed *= 1.6;
        // Non-looping clips hold their last frame: a dead body stays on the ground.
        var frame = entry.Loop == true ? (int)elapsed % frames : Math.Min(frames - 1, (int)elapsed);
        var f = meta.Frames[frame];
        var source = new XRectangle(f.X, f.Y, f.W, f.H);
        var tint = character.Tint is { Length: 7 } hex ? new XColor(Convert.ToInt32(hex[1..3], 16), Convert.ToInt32(hex[3..5], 16), Convert.ToInt32(hex[5..7], 16)) : XColor.White;
        if (actor.Action == "windup" && actor.Team == "hostile") tint = XColor.Lerp(tint, new XColor(255, 90, 90), .45f);
        var pose = feel.PoseOf(actor, feelNow); tint = Hurt(tint, pose);
        // Metres per pixel from the clip's camera: the chibi is 2.22 m in every clip (world law).
        var metresPerPixel = (float)(meta.CameraSize / meta.FrameWidth / TheEnd.Runtime.Library.WorldLaw.ComposerUnitsPerMetre);
        var flip = DrawnLeft(actor);
        var pivot = new XPoint(flip ? f.W - f.PivotX : f.PivotX, f.PivotY);
        batch!.Draw(sheet.Texture, position, source, tint, (float)pose.Lean, pivot, new XPoint(metresPerPixel), flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        return true;
    }

    /// <summary>Where the enemies' blows will fall is shown only when asked for among the cheats: a blow is read from the one who raises it.</summary>
    private bool ShowsZones => playWorld?.Cheats?.Zones == true;
    private void DrawTelegraph(ActorState actor, ProjectDocument project, bool isHero)
    {
        var origin = new XPoint((float)actor.X, (float)actor.Z);
        var facing = new XPoint((float)(actor.AttackFacingX ?? actor.FacingX), (float)(actor.AttackFacingZ ?? actor.FacingZ));
        // A heavy blow, ready: gold, to be told from an ordinary one at a glance.
        var color = actor.Heavy == true ? new XColor(255, 190, 50, isHero ? 90 : 170) : isHero ? new XColor(110, 180, 255, 70) : new XColor(255, 50, 40, 150);
        if (actor.CastSkillId is { } skillId && project.Skills.FirstOrDefault(s => s.Id == skillId) is { } skill)
        {
            switch (skill.Shape)
            {
                case GameWorld.Leap: DrawLeapAim(actor, skill, isHero); break;
                case GameWorld.Slam: DrawSlamAim(actor, skill, isHero); break;
                case SkillBlow.Spin: DrawWhirlReach(actor, skill, project, isHero); break;
                case SkillBlow.Lunge: DrawLungeWay(actor, skill, project, origin, facing, isHero); break;
                case SkillBlow.Double when playWorld is { } fight && MeleeView.Current(project, fight, actor) is { } twice: DrawFan(origin, facing, (float)twice.Reach + .4f, (float)Math.Abs((twice.ArcTo ?? 0) - (twice.ArcFrom ?? 0)), color); break;
                case "projectile" or "dash": DrawBeam(origin, facing, (float)skill.Range, (float)skill.Radius * 2, color); break;
                case "cone" or SkillRules.Bash: DrawFan(origin, facing, (float)skill.Range, (float)(skill.ArcDegrees ?? 90), color); break;
                case "area":
                    var target = new XPoint((float)(actor.CastX ?? actor.X), (float)(actor.CastZ ?? actor.Z));
                    var delta = target - origin; if (delta.Length() > skill.Range) target = origin + Vector2.Normalize(delta) * (float)skill.Range;
                    batch!.Draw(circle!, target, null, color, 0, new XPoint(CircleSize / 2f), new XPoint((float)skill.Radius * 2 / CircleSize), SpriteEffects.None, 0); break;
            }
            return;
        }
        if (playWorld is null || TheEnd.Runtime.Gameplay.MeleeView.Current(project, playWorld, actor) is not { } attack) return;
        // A wolf leaps farther than its teeth reach: the whole strip it may land in.
        if (Beasts.BeastOf(project.Characters.FirstOrDefault(c => c.Id == actor.CharacterId)?.MotionSet) is not null) { DrawBeam(origin, facing, (float)(attack.Reach + GameWorld.PounceDistance), .9f, color); return; }
        // The ground the blade will sweep: a fan for a slash, a narrow line for a thrust.
        if (attack.Type == TheEnd.Runtime.Gameplay.GameWorld.Shot) { DrawBeam(origin, facing, (float)attack.Reach, .1f, new XColor(color.R, color.G, color.B, (byte)(color.A * .6f))); return; }
        if (attack.Type == "thrust") { DrawBeam(origin, facing, (float)attack.Reach + .4f, .5f, color); return; }
        double from = attack.ArcFrom ?? 0, to = attack.ArcTo ?? 0, middle = (from + to) / 2 * Math.PI / 180;
        var (sin, cos) = Math.SinCos(middle);
        var turned = new XPoint((float)(facing.X * cos - facing.Y * sin), (float)(facing.X * sin + facing.Y * cos));
        DrawFan(origin, turned, (float)attack.Reach + .4f, (float)Math.Abs(to - from), color);
    }
    private void DrawAreaWarning(EffectState effect, ProjectDocument project, float px)
    {
        if (project.Skills.FirstOrDefault(s => s.Id == effect.SkillId) is not { } skill) return;
        var center = new XPoint((float)effect.X, (float)effect.Z);
        var progress = (float)Math.Clamp(effect.Time / Math.Max(.001, skill.DelayMs / 1000), 0, 1);
        DrawRing(center, (float)skill.Radius, Math.Max(px * 2, .04f), new XColor(255, 90, 60, 220));
        batch!.Draw(circle!, center, null, new XColor(255, 80, 40, 110), 0, new XPoint(CircleSize / 2f), new XPoint((float)skill.Radius * 2 * progress / CircleSize), SpriteEffects.None, 0);
    }
    private void DrawAim(ActorState hero, SkillDefinition skill, XPoint target)
    {
        var origin = new XPoint((float)hero.X, (float)hero.Z); var delta = target - origin;
        var facing = delta.LengthSquared() < 1e-6f ? new XPoint((float)hero.FacingX, (float)hero.FacingZ) : Vector2.Normalize(delta);
        var color = new XColor(120, 200, 255, 70);
        switch (skill.Shape)
        {
            case "area":
                var point = delta.Length() > skill.Range ? origin + facing * (float)skill.Range : target;
                DrawRing(origin, (float)skill.Range, .05f, new XColor(120, 200, 255, 90));
                batch!.Draw(circle!, point, null, color, 0, new XPoint(CircleSize / 2f), new XPoint((float)skill.Radius * 2 / CircleSize), SpriteEffects.None, 0); break;
            case "cone" or SkillRules.Bash: DrawFan(origin, facing, (float)skill.Range, (float)(skill.ArcDegrees ?? 90), color); break;
            default: DrawBeam(origin, facing, (float)skill.Range, (float)skill.Radius * 2, color); break;
        }
    }
    private void DrawEffect(EffectState effect, ProjectDocument project)
    {
        if (effect.Kind is "arrow" or "stuck") { if (!OnGround(effect)) DrawArrow(effect); return; }
        if (project.Skills.FirstOrDefault(s => s.Id == effect.SkillId) is not { } skill || skill.Shape is GameWorld.Leap or GameWorld.Slam) return;
        if (skill.Shape == GameWorld.Heal) { DrawHealing(effect, project); return; }
        if (skill.Shape == SkillRules.Bash) { DrawBash(effect, skill); return; }
        var entryId = effect.Kind == "impact" ? skill.ImpactVfxEntryId ?? skill.VfxEntryId : skill.VfxEntryId;
        var center = new XPoint((float)effect.X, (float)effect.Z);
        var angle = MathF.Atan2((float)effect.DirZ, (float)effect.DirX);
        if (entryId is { Length: > 0 } && LibraryTexture(entryId) is { } sheet)
        {
            var frames = (int)(sheet.Entry.Frames ?? 1); var fps = sheet.Entry.Fps ?? 12;
            var time = effect.Kind == "projectile" ? (DateTime.UtcNow - playStarted).TotalSeconds : effect.Time;
            var frame = sheet.Entry.Loop == true ? (int)(time * fps) % frames : Math.Min(frames - 1, (int)(time * fps));
            var w = sheet.Texture.Width / frames; var h = sheet.Texture.Height; var size = (float)sheet.Entry.WorldWidth;
            batch!.Draw(sheet.Texture, center, new XRectangle(frame * w, 0, w, h), XColor.White, effect.Kind == "projectile" || skill.Shape is "cone" or "dash" ? angle : 0,
                new XPoint(w / 2f, h / 2f), new XPoint(size / w), SpriteEffects.None, 0);
            return;
        }
        // No art assigned yet: a plain glowing marker keeps the effect readable.
        var fade = effect.Kind == "impact" ? 1 - (float)Math.Min(1, effect.Time / .45) : 1;
        batch!.Draw(circle!, center, null, new XColor(255, 170, 60) * fade, 0, new XPoint(CircleSize / 2f), new XPoint((float)Math.Max(.3, skill.Radius) * 2 / CircleSize), SpriteEffects.None, 0);
    }
    private (Texture2D Texture, LibraryEntry Entry)? LibraryTexture(string entryId)
    {
        var key = VisualKey(entryId);
        if (vfx.TryGetValue(key, out var ready)) return ready;
        if (play is not { } attachment || !vfxLoading.Add(key)) return null;
        _ = LoadLibraryTexture(attachment, entryId, key);
        return null;
    }
    /// <summary>Art belongs to a package: another publication may hold another drawing under the same entry.</summary>
    private string VisualKey(string entryId) => (play?.Package.Id ?? "") + ":" + entryId;
    private sealed record ClipFrame(int X, int Y, int W, int H, float PivotX, float PivotY);
    private sealed record ClipMeta(double CameraSize, double FrameWidth, ClipFrame[] Frames);
    private readonly Dictionary<string, ClipMeta> clipMeta = [];
    private async Task LoadLibraryTexture(PlayAttachment attachment, string entryId, string key)
    {
        try
        {
            // The package holds its own art; the library only serves packages published before that.
            LibrarySource source; string? clipFile;
            if (attachment.Package.Visuals.FirstOrDefault(v => v.EntryId == entryId) is { } packaged)
            {
                source = new(packaged.Entry, attachment.Sessions.VisualFile(packaged.Image) ?? throw new FileNotFoundException("Нет файла " + entryId), (int)packaged.X, (int)packaged.Y, (int)packaged.Width, (int)packaged.Height);
                clipFile = packaged.Clip is { } clipAsset ? attachment.Sessions.VisualFile(clipAsset) : null;
            }
            else if (attachment.Library is { } library && attachment.Package.Visuals.Count == 0)
            {
                source = library.Find(entryId);
                clipFile = Path.ChangeExtension(source.File, ".json");
            }
            else return;
            if (source.Entry.Group == "chibi-motion")
            {
                // Composer clip metadata: camera size and per-frame rectangles/root pivots.
                using var json = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(clipFile ?? throw new FileNotFoundException("Нет данных клипа " + entryId)));
                var root = json.RootElement;
                clipMeta[key] = new(root.GetProperty("camera").GetProperty("size").GetDouble(), root.GetProperty("frameWidth").GetDouble(),
                    root.GetProperty("frames").EnumerateArray().Select(f => new ClipFrame(f.GetProperty("x").GetInt32(), f.GetProperty("y").GetInt32(), f.GetProperty("w").GetInt32(), f.GetProperty("h").GetInt32(),
                        (float)f.GetProperty("rootPivot").GetProperty("x").GetDouble(), (float)f.GetProperty("rootPivot").GetProperty("y").GetDouble())).ToArray());
            }
            var png = await stills.StillAsync(source.File, source.X, source.Y, source.Width, source.Height, 4096);
            if (device is null || device.IsDisposed) return;
            using var bytes = new MemoryStream(png);
            vfx[key] = (Texture2D.FromStream(device, bytes), source.Entry);
        }
        catch (Exception error) when (error is IOException or KeyNotFoundException or InvalidDataException or InvalidOperationException or NotSupportedException or System.Text.Json.JsonException) { }
    }

    private void DrawFan(XPoint origin, XPoint facing, float range, float arcDegrees, XColor color)
    {
        var center = MathF.Atan2(facing.Y, facing.X); var half = MathHelper.ToRadians(Math.Min(360, arcDegrees)) / 2;
        var steps = Math.Max(6, (int)(arcDegrees / 4));
        for (var i = 0; i <= steps; i++)
        {
            var a = center - half + 2 * half * i / steps;
            DrawLine(origin, origin + new XPoint(MathF.Cos(a), MathF.Sin(a)) * range, range * MathF.Sin(half / steps) * 2.2f + .02f, color * .5f);
        }
        // Readable border: the edge the player must step past to dodge.
        var edge = new XColor(color.R, color.G, color.B, (byte)230);
        DrawLine(origin, origin + new XPoint(MathF.Cos(center - half), MathF.Sin(center - half)) * range, .06f, edge);
        DrawLine(origin, origin + new XPoint(MathF.Cos(center + half), MathF.Sin(center + half)) * range, .06f, edge);
        for (var i = 0; i < steps; i++)
        {
            float a = center - half + 2 * half * i / steps, b = center - half + 2 * half * (i + 1) / steps;
            DrawLine(origin + new XPoint(MathF.Cos(a), MathF.Sin(a)) * range, origin + new XPoint(MathF.Cos(b), MathF.Sin(b)) * range, .06f, edge);
        }
    }
    private void DrawBeam(XPoint origin, XPoint facing, float range, float width, XColor color) =>
        DrawLine(origin, origin + facing * range, Math.Max(.1f, width), color);
    private void DrawRing(XPoint center, float radius, float thickness, XColor color)
    {
        const int segments = 48;
        for (var i = 0; i < segments; i++)
        {
            float a = MathF.Tau * i / segments, b = MathF.Tau * (i + 1) / segments;
            DrawLine(center + new XPoint(MathF.Cos(a), MathF.Sin(a)) * radius, center + new XPoint(MathF.Cos(b), MathF.Sin(b)) * radius, thickness, color);
        }
    }

    /// <summary>The figure drawn under a point of the ground: from above the head to just below the feet.</summary>
    private ActorState? FigureAt(GameWorldState world, XPoint at, bool hostileOnly) => PlayPick.Figure(world, LookOfActor, at.X, at.Y, hostileOnly);
    private string? LookOfActor(string characterId) => playCharacters.GetValueOrDefault(characterId)?.MotionSet;

    private const double TargetKept = 45;
    /// <summary>The picked one gets a double ring under its feet; with the weapon out, the enemy under the cursor a thin one.</summary>
    private void DrawTargets(GameWorldState world, XPoint cursor, float px)
    {
        var line = Math.Max(px * 2, .03f);
        var chosen = chosenTargetId is null ? null : world.Actors.FirstOrDefault(a => a.Id == chosenTargetId && a.Action != "dead" && Math.Abs(a.X - world.Actors[0].X) < TargetKept && Math.Abs(a.Z - world.Actors[0].Z) < TargetKept);
        if (chosen is null) chosenTargetId = null;
        else
        {
            var at = new XPoint((float)chosen.X, (float)chosen.Z); var beat = .5f + .5f * MathF.Sin((float)(DateTime.UtcNow - playStarted).TotalSeconds * 6);
            // Red for one to be fought, amber for a beast or an enemy looked at in peace, green for people.
            var (strong, pale) = chosen.Team != "hostile" && !(world.CombatMode && chosen.Team == "neutral") ? (new XColor(90, 200, 105, 235), new XColor(160, 235, 160)) : world.CombatMode ? (new XColor(235, 45, 40, 235), new XColor(255, 120, 90)) : (new XColor(236, 170, 60, 235), new XColor(255, 215, 130));
            var wide = playCharacters.GetValueOrDefault(chosen.CharacterId) is { } shown && Beasts.BeastOf(shown.MotionSet) is { } beast ? (float)Math.Max(1, Beasts.LifeOf(Beasts.KindOf(beast)).Size * (chosen.Growth ?? 1)) : 1;
            DrawRing(at, .62f * wide, line * 2.2f, strong);
            DrawRing(at, .78f * wide + beat * .06f, line, pale * ((120 + beat * 100) / 255));
        }
        if (world.CombatMode && aimingSlot is null && FigureAt(world, cursor, hostileOnly: true) is { } hover && hover.Id != chosenTargetId)
            DrawRing(new((float)hover.X, (float)hover.Z), .62f, line, new XColor(255, 150, 120, 170));
    }

    /// <summary>Play input. Returns true when the message was consumed.</summary>
    private bool PlayInput(IntPtr hwnd, int msg, IntPtr wParam, XPoint point, bool repeated = false)
    {
        var attachment = play!;
        msg = msg switch { 0x0203 => 0x0201, 0x0206 => 0x0204, _ => msg }; // A quick second press comes as a double click; for the game it is a press.
        const int WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_RBUTTONDOWN = 0x0204, WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, MK_LBUTTON = 1, WM_RBUTTONUP = 0x0205, MK_RBUTTON = 2;
        if (msg == WM_RBUTTONUP && !charging) return false;
        if (msg == WM_MOUSEMOVE && !guarding && !charging && !smithing && fitRow < 0 && leapKey is null) { mouse = point; return false; }
        if (msg is not (WM_MOUSEMOVE or WM_LBUTTONDOWN or WM_LBUTTONUP or WM_RBUTTONDOWN or WM_RBUTTONUP or WM_KEYDOWN or WM_KEYUP)) return false;
        GameWorldState? world;
        try { world = attachment.Sessions.Frame(attachment.SessionId); } catch (KeyNotFoundException) { world = null; }
        if (world is null || !GetClientRect(hwnd, out var rect)) return true;
        // A click means what is on the screen: everyone stands where they were last drawn.
        if (playWorld is { } drawn && drawn.Actors[0].CharacterId == world.Actors[0].CharacterId) world = world with { Actors = drawn.Actors };
        var camera = PlayCamera(rect.Right, rect.Bottom, world.Actors[0]);
        void Send(PlayerInput input)
        {
            try { attachment.Sessions.Order(attachment.SessionId, input); }
            catch (Exception error) when (error is InvalidDataException or KeyNotFoundException) { PlayMessage?.Invoke(error.Message); }
        }
        // On a wall the hero aims at what is on the same height: the picture of it is so much higher than its place.
        var up = world.Actors[0].Up ?? 0;
        var space = attachment.Project.Spaces[0];
        var room = Rooms.At(attachment.Project, world.Actors[0].X, world.Actors[0].Z);
        XPoint Clamp(XPoint p) => room is not null ? new(Math.Clamp(p.X, (float)room.X + .01f, (float)(room.X + room.Width) - .01f), Math.Clamp(p.Y, (float)room.Z + .01f, (float)(room.Z + room.Depth) - .01f))
            : new(Math.Clamp(p.X, 0, (float)space.Width), Math.Clamp(p.Y, 0, (float)space.Depth));
        // The guard follows the cursor while the left button is down; let go (here or outside the window) and it ends.
        if (msg == WM_MOUSEMOVE)
        {
            mouse = point;
            var at = Clamp(ScreenToWorld(point, camera));
            if (leapKey is not null) { Send(new() { Type = "aim", X = at.X, Z = at.Y + up }); return false; }
            if (fitRow >= 0) { if ((wParam.ToInt64() & MK_LBUTTON) == 0 || !FitOpen(world)) fitRow = -1; else if (FitOrderAt(world.Forge!, rect.Right, point.X, fitRow) is { } pull) Send(pull); return false; }
            if (smithing) { if ((wParam.ToInt64() & MK_LBUTTON) != 0) Send(new() { Type = "forgeAim", X = at.X }); else { smithing = false; Send(new() { Type = "forge", Held = false }); } return false; }
            if (charging && (wParam.ToInt64() & MK_RBUTTON) == 0) { charging = false; Send(new() { Type = "release" }); }
            if (!guarding) return false;
            if ((wParam.ToInt64() & MK_LBUTTON) == 0) { guarding = false; Send(new() { Type = "unguard" }); }
            else Send(new() { Type = "aim", X = at.X, Z = at.Y + up });
            return false;
        }
        if (msg == WM_RBUTTONUP)
        {
            // Let go: the raised blow goes out now, heavy if it has gathered its strength, ordinary if not.
            charging = false; if (!guarding) ReleaseCapture();
            Send(new() { Type = "release" });
            return true;
        }
        if (msg == WM_LBUTTONUP)
        {
            if (fitRow >= 0) { fitRow = -1; ReleaseCapture(); return true; }
            if (smithing) { smithing = false; ReleaseCapture(); Send(new() { Type = "forge", Held = false }); return true; }
            if (throwing) { throwing = false; ReleaseCapture(); var where = ScreenToWorld(point, camera); Send(new() { Type = "throw", X = where.X, Z = where.Y + up }); return true; }
            if (barDrag is { } moved)
            {
                // Carried to another place it goes there, carried off the bar it leaves its button.
                barDrag = null; ReleaseCapture(); var bar = PlayerHud.For(rect.Right, rect.Bottom);
                if (PlayerHud.SlotAt(bar, point.X, point.Y) is { } there) { if (there != moved && SkillFor(attachment.Project, world, moved) is { } carried) Send(new() { Type = "assignSkill", SkillId = carried.Id, Slot = there }); }
                else if (!bar.Bar.Has(point.X, point.Y)) Send(new() { Type = "assignSkill", SkillId = "", Slot = moved });
                return true;
            }
            if (guarding) { guarding = false; if (!charging) ReleaseCapture(); Send(new() { Type = "unguard" }); }
            return true;
        }
        // While the hero goes through a door the picture is not the place they are in.
        if (passage is not null && msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN) { SetFocus(hwnd); mouse = point; return true; }
        if (doorMenu is { } asked && msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN)
        {
            SetFocus(hwnd); mouse = point; var row = DoorMenuRows(rect.Right, rect.Bottom).Find(r => point.X >= r.Box.X && point.X <= r.Box.X + r.Box.Width && point.Y >= r.Box.Y && point.Y < r.Box.Y + r.Box.Height);
            doorMenu = null; if (row.Order is not null) Send(new() { Type = row.Order, TargetId = asked.DoorId });
            return true; // a click beside the choices only puts them away
        }
        if (msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN && heapMenu is not null) { SetFocus(hwnd); mouse = point; HeapMenuClick(world, point, rect.Right, rect.Bottom, Send); return true; }
        if (msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN && thingMenu is not null) { SetFocus(hwnd); mouse = point; ThingMenuClick(attachment.Project, world, point, rect.Right, rect.Bottom, Send); return true; }
        if (msg == WM_LBUTTONDOWN && world.Forge is { } blank && ForgeButtons(blank, world, rect.Right).FirstOrDefault(b => b.At.Has(point.X, point.Y)) is { Order: { } order }) { SetFocus(hwnd); mouse = point; if (PartsOnShelf(order).Count > 0) OpenShelf(order, blank, rect.Bottom); else Send(order == GameWorld.CheatForge ? new() { Type = "cheat", TargetId = order } : new() { Type = "forgeDo", ChoiceId = order }); return true; }
        if (msg == WM_LBUTTONDOWN && MetalOrderAt(world, rect.Right, point.X, point.Y) is { } ore) { SetFocus(hwnd); mouse = point; Send(ore); return true; }
        if (msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN && ShelfClick(world, point.X, point.Y, rect.Right, rect.Bottom, msg == WM_LBUTTONDOWN, Send)) { SetFocus(hwnd); mouse = point; return true; }
        if (msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN && FitOpen(world) && FitPlate(rect.Right).Has(point.X, point.Y))
        {
            // The window keeps the clicks on it from the map under it.
            SetFocus(hwnd); mouse = point; if (msg == WM_LBUTTONDOWN && FitRowAt(rect.Right, point.X, point.Y) is >= 0 and var pulled) { fitRow = pulled; SetCapture(hwnd); if (FitOrderAt(world.Forge!, rect.Right, point.X, pulled) is { } set) Send(set); }
            else if (msg == WM_LBUTTONDOWN && PaintOrderAt(rect.Right, point.X, point.Y) is { } paint) Send(paint);
            return true;
        }
        // The hero's corner takes its clicks: the map under it does not hear them.
        if (msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN && PlayerHud.For(rect.Right, rect.Bottom) is var corner && PlayerHud.Covers(corner, point.X, point.Y))
        {
            SetFocus(hwnd); mouse = point;
            if (QuickClick(corner, world, point, msg == WM_RBUTTONDOWN, Send)) return true;
            if (PlayerHud.SlotAt(corner, point.X, point.Y) is { } place)
            {
                // The bar is arranged with its window open; in the fight a stray click changes nothing.
                if (PlayerWindow != PlayerHud.Skills) return true;
                if (msg == WM_RBUTTONDOWN) Send(new() { Type = "assignSkill", SkillId = "", Slot = place });
                else if (PickedSkill is { } given) { Send(new() { Type = "assignSkill", SkillId = given, Slot = place }); PickedSkill = null; }
                else if (SkillFor(attachment.Project, world, place) is not null) { barDrag = place; SetCapture(hwnd); }
                return true;
            }
            if (msg == WM_LBUTTONDOWN && PlayerHud.ButtonAt(corner, point.X, point.Y) is { } button) { if (button.Id == PlayerHud.Weapon) Send(new() { Type = "toggleCombat" }); else PlayerWindowRequested?.Invoke(button.Id); }
            return true;
        }
        if (msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN && CardAt(world, rect.Right, rect.Bottom, room is null) is { } card && card.Panel.Has(point.X, point.Y)) { SetFocus(hwnd); mouse = point; return true; }
        if (msg == WM_LBUTTONDOWN)
        {
            // The left button never strikes (the fight is on the right, as in LoL). It picks an enemy, and with the weapon out it raises the guard
            // towards the cursor: a tap in time parries, holding it blocks.
            SetFocus(hwnd); mouse = point;
            if (aimingSlot is not null) return true;
            if (world.Carrying is not null) { throwing = true; SetCapture(hwnd); Send(new() { Type = "windThrow" }); return true; }
            var at = Clamp(ScreenToWorld(point, camera));
            if (!world.CombatMode && world.Forge is { } smithy && smithy.Stage is not (Forging.Done or Forging.Scrap or Forging.Fits) && Forging.StationAt(smithy, at.X, at.Y) is { } place && (smithy.Stage != Forging.Empty || place.Id == Forging.Hearth)) { chosenTargetId = null; smithing = true; SetCapture(hwnd); Send(new() { Type = "forge", X = at.X, Z = at.Y, Held = true }); return true; }
            if (!world.CombatMode && PlayPick.Loot(world, LookOfActor, at.X, at.Y) is { } prey) { chosenTargetId = null; SearchedBody = prey.Id; Send(new() { Type = "interact", TargetId = prey.Id }); return true; }
            // At peace it only looks at whoever stands there; past them the look is dropped.
            if (!world.CombatMode && (chosenTargetId = FigureAt(world, at, hostileOnly: false)?.Id) is not null) return true;
            if (!world.CombatMode && FigureAt(world, at, hostileOnly: false) is null && DoorClick(attachment, world, ScreenToWorld(point, camera), point, Send)) return true;
            if (!world.CombatMode && FigureAt(world, at, hostileOnly: false) is null && BodyAt(world, at) is { } lying) { SearchedBody = lying.Id; Send(new() { Type = "interact", TargetId = lying.Id }); return true; }
            if (!world.CombatMode && GateAt(attachment.Project, world, ScreenToWorld(point, camera), leaves: false) is { } leaf) { Send(new() { Type = "useGate", TargetId = leaf }); return true; }
            if (!world.CombatMode && FigureAt(world, at, hostileOnly: false) is null && HeapUnder(attachment.Project, world, at) is { } goods) { heapMenu = (goods.Owner!, goods.Id, point); return true; }
            if (!world.CombatMode && PlantAt(attachment.Project, world, at) is { } bush) { Send(new() { Type = "pickPlant", TargetId = bush.Id }); return true; }
            // Only the left button: with the right one the hero walks through the field.
            if (!world.CombatMode && LabourWords.Bed(world, at.X, at.Y) is { Works: true }) { Send(new() { Type = "workBed", X = at.X, Z = at.Y }); return true; }
            if (!world.CombatMode && ThingAt(attachment.Project, ScreenToWorld(point, camera)) is { } usable) { thingMenu = (usable, point); return true; }
            if (!world.CombatMode && OnHorse(world, at)) { if (PlayerWindow != PlayerHud.Horse) PlayerWindowRequested?.Invoke(PlayerHud.Horse); return true; }
            var picked = FigureAt(world, at, hostileOnly: true);
            chosenTargetId = picked?.Id;
            if (world.CombatMode)
            {
                guarding = true; SetCapture(hwnd);
                Send(new() { Type = "guard", X = picked?.X ?? at.X, Z = picked is { } aimedAt ? aimedAt.Z + (aimedAt.Up ?? 0) : at.Y + up });
            }
            return true;
        }
        if (msg == WM_RBUTTONDOWN)
        {
            SetFocus(hwnd); mouse = point; aimingSlot = null; SearchedBody = null;
            var target = Clamp(ScreenToWorld(point, camera));
            var hero = world.Actors[0];
            // The click area is the drawn figure: from above the head to just below the feet.
            var foe = world.CombatMode ? FigureAt(world, target, hostileOnly: true) : null;
            if (foe is null && PlayPick.Loot(world, LookOfActor, target.X, target.Y) is { } prey) { chosenTargetId = null; SearchedBody = prey.Id; Send(new() { Type = "interact", TargetId = prey.Id }); return true; }
            var actor = foe ?? FigureAt(world, target, hostileOnly: false);
            // At peace a click on anyone, beast or person, brings the hero up to them and shows who it is. A second one on a person talks to them.
            if (actor is not null && !world.CombatMode)
            {
                // A guard who is after the hero is spoken to at once: there is no time for a second click.
                var chasing = actor.Team == "hostile" && attachment.Project.Characters.FirstOrDefault(c => c.Id == actor.CharacterId)?.SocialRole == "guard";
                var again = chasing || chosenTargetId == actor.Id && actor.Team != "hostile"; chosenTargetId = actor.Id;
                Send(new() { Type = again ? "interact" : "approach", TargetId = actor.Id }); return true;
            }
            chosenTargetId = null;
            if (actor is not null && actor.Team is "hostile" or "neutral")
            {
                // The weapon is out: whoever is clicked is picked, marked and fought, a peaceful one too. To talk, the weapon is put away.
                chosenTargetId = actor.Id; charging = true; SetCapture(hwnd); Send(new() { Type = "attack", TargetId = actor.Id, Held = true });
                return true;
            }
            if (actor is not null) { chosenTargetId = actor.Id; Send(new() { Type = "interact", TargetId = actor.Id }); return true; }
            if (OnHorse(world, target)) { Send(new() { Type = "mount" }); return true; }
            // Before the placements: the loot lies where the enemy stood, and that place still answers for the enemy.
            if (BodyAt(world, target) is { } body) { SearchedBody = body.Id; Send(new() { Type = "interact", TargetId = body.Id }); return true; }
            if (PouchAt(world, target) is { } pouch) { Send(new() { Type = "takeAll", TargetId = pouch.Id }); return true; }
            if (DoorClick(attachment, world, ScreenToWorld(point, camera), point, Send)) return true;
            if (!world.CombatMode && HeapUnder(attachment.Project, world, target) is { } heap) { heapMenu = (heap.Owner!, heap.Id, point); return true; }
            if (!world.CombatMode && PlantAt(attachment.Project, world, target) is { } plant) { Send(new() { Type = "pickPlant", TargetId = plant.Id }); return true; }
            var placedKind = attachment.Project.Placements.ToDictionary(p => p.Id, p => p.Kind);
            var placement = drawList?.Placements.Where(p => (p.Components.Links?.DefinitionId is { Length: > 0 } || p.Components.Interaction is { Enabled: true }) && PlayPick.StaysPut(world, p.Id, placedKind.GetValueOrDefault(p.Id)))
                .Select(p => (Placement: p, Sprite: drawList.Sprites.FirstOrDefault(s => s.Id == p.Id)))
                .Where(x => x.Sprite is not null && Hit(x.Sprite, target)).Select(x => x.Placement).FirstOrDefault();
            if (ThingAt(attachment.Project, ScreenToWorld(point, camera)) is { } thing && (world.CombatMode || placement?.Id != thing))
            {
                if (!world.CombatMode) { thingMenu = (thing, point); return true; }
                charging = true; SetCapture(hwnd); Send(new() { Type = "smashThing", TargetId = thing, Held = true }); return true;
            }
            if (placement is not null) { Send(new() { Type = "interact", TargetId = placement.Id }); return true; }
            // A step on open ground leaves the fight, as in LoL: the pick is dropped.
            if (GateAt(attachment.Project, world, ScreenToWorld(point, camera), leaves: true) is { } gate) { Send(new() { Type = "useGate", TargetId = gate }); return true; }
            var goal = PlaceAt(attachment.Project, world, target); Send(new() { Type = "moveTo", X = goal.X, Z = goal.Z });
            return true;
        }
        var key = (int)wParam.ToInt64();
        var slot = key switch { 0x51 => 0, 0x57 => 1, 0x45 => 2, 0x52 => 3, 0x41 => 4, 0x53 => 5, 0x44 => 6, 0x46 => 7, _ => -1 }; // Q W E R A S D F
        if (msg == WM_KEYDOWN)
        {
            if (slot >= 0 && PlayerWindow == PlayerHud.Skills && PickedSkill is { } chosen) { Send(new() { Type = "assignSkill", SkillId = chosen, Slot = slot }); PickedSkill = null; return true; }
            if (slot >= 0 && SkillFor(attachment.Project, world, slot) is { Shape: GameWorld.Leap or GameWorld.Slam or SkillBlow.Spin or SkillBlow.Double or SkillBlow.Lunge } leap)
            {
                // Held, not pressed: the crouch or the whirl begins at once and is let go with the button; a double blow answers the press itself. Repeats are not new presses.
                if (leapKey is not null) return true;
                var there = Clamp(ScreenToWorld(mouse, camera)); (leapKey, leapSkill, aimingSlot) = (key, leap.Id, null);
                Send(new() { Type = "cast", SkillId = leap.Id, X = there.X, Z = there.Y + up, Held = true });
                return true;
            }
            // Healing has nothing to aim at: the press itself is the word.
            if (slot >= 0 && SkillFor(attachment.Project, world, slot) is { Shape: GameWorld.Heal } heals) { if (!repeated) Send(new() { Type = "cast", SkillId = heals.Id, X = world.Actors[0].X, Z = world.Actors[0].Z }); return true; }
            if (slot >= 0) { if (SkillFor(attachment.Project, world, slot) is not null) aimingSlot = slot; else PlayMessage?.Invoke("Слот пуст: умения — K."); return true; }
            if (key == 0x5A) { Send(new() { Type = "toggleCombat" }); return true; }   // Z, sneaking (Ctrl) as well
            // H: off the horse, onto it when it is at hand, else a whistle.
            if (key == 0x48) { if (!repeated && world.ActiveDialogue is null) Send(new() { Type = world.Horse is { } own ? own.Mounted ? "dismount" : Math.Abs(own.X - world.Actors[0].X) + Math.Abs(own.Z - world.Actors[0].Z) < 9 ? "mount" : "callHorse" : "callHorse" }); return true; }
            if (key is 0x50 or 0x49 or 0x4A or 0x43 or 0x4B or 0x54 or 0x59 or 0x4F) { PlayerWindowRequested?.Invoke(key switch { 0x50 => PlayerHud.Trades, 0x4F => PlayerHud.Options, 0x59 => PlayerHud.Cheats, 0x54 => PlayerHud.Wait, 0x49 => PlayerHud.Bag, 0x43 => PlayerHud.Hero, 0x4B => PlayerHud.Skills, _ => PlayerHud.Quests }); return true; }   // I, J, C, K, P, T
            if (key == 0x55) { if (!repeated) PanelsToggled?.Invoke(); return true; }  // U
            if (key == 0x58) { Send(new() { Type = "stop" }); return true; }           // X
            // V: a quick step toward the pointer, once for each press.
            if (key == 0x56) { if (!repeated && world.ActiveDialogue is null && world.ActiveInteraction is null) { var there = Clamp(ScreenToWorld(mouse, camera)); Send(new() { Type = "dodge", X = there.X, Z = there.Y + up }); } return true; }
            if (key == 0x72) { ToggleCombatDebug(); return true; }                     // F3: combat debug picture
            if (key == 0x1B)   // Esc: first closes a conversation or event, only then leaves the game
            {
                if (world.WaitingUntil is not null) Send(new() { Type = "stopWait" });
                else if (doorMenu is not null) doorMenu = null;
                else if (heapMenu is not null) heapMenu = null;
                else if (thingMenu is not null) thingMenu = null;
                else if (aimingSlot is not null) aimingSlot = null;
                else if (SearchedBody is not null) SearchedBody = null;
                else if (world.Actors[0].Action == "windup" && world.Actors[0].CastSkillId is not null) Send(new() { Type = "stop" });
                else if (world.ActiveDialogue is not null) Send(new() { Type = "closeDialogue" });
                else if (world.ActiveInteraction is not null) Send(new() { Type = "closeInteraction" });
                else if (world.BoardId is not null) Send(new() { Type = "closeBoard" });
                else if (world.ShopNpcId is not null || world.StableNpcId is not null) Send(new() { Type = "closeShop" });
                else if (PlayerWindow is not null) PlayerWindowRequested?.Invoke("");
                else if (LastCrawl is not null) crawlLeft = LastCrawl;
                else PlayExitRequested?.Invoke();
                return true;
            }
            // A line with one way on: space or Enter is enough.
            if (key is 0x20 or 0x0D && world.ActiveDialogue is { } line && (line.Choices.Count <= 1 || line.Choices[0].Id == GameWorld.NextLine))
            {
                hopHeld = true; if (repeated || !TalkPace.Ready(line)) return true; // held down it does not run through the talk
                if (line.Choices.Count == 0) Send(new() { Type = "closeDialogue" });
                else if (line.Choices[0].Available) Send(new() { Type = "chooseDialogue", DialogueId = line.DialogueId, ChoiceId = line.Choices[0].Id });
                return true;
            }
            // One press, one hop: holding the button does not make a hare of the hero.
            if (key == Space) { if (!hopHeld && world.ActiveDialogue is null && world.ActiveInteraction is null) Send(new() { Type = "jump" }); hopHeld = true; return true; }
            if (key == 0x31 && world.ActiveDialogue is { Choices.Count: 0 } last) { if (TalkPace.Ready(last)) Send(new() { Type = "closeDialogue" }); return true; }
            if (key is >= 0x31 and <= 0x39 && (world.ActiveDialogue is not null || world.ActiveInteraction is not null))   // 1..9 choose the answer
            {
                var index = key - 0x31; if (repeated || world.ActiveDialogue is { } fresh && !TalkPace.Ready(fresh)) return true;
                if (world.ActiveDialogue is { } dlg && index < dlg.Choices.Count && dlg.Choices[index].Available) Send(new() { Type = "chooseDialogue", DialogueId = dlg.DialogueId, ChoiceId = dlg.Choices[index].Id });
                else if (world.ActiveInteraction is { } inter && index < inter.Choices.Count && inter.Choices[index].Available) Send(new() { Type = "chooseInteraction", InteractionId = inter.InteractionId, ChoiceId = inter.Choices[index].Id });
                return true;
            }
            if (QuickKeyDown(key, repeated, Send)) return true;   // 1..0, Ё
            if (key == 0x09) { PlayPanelRequested?.Invoke(); return true; }             // Tab
            return false;
        }
        if (leapKey == key) { LetGoLeap(attachment); return true; }
        if (slot >= 0 && aimingSlot == slot && SkillFor(attachment.Project, world, slot) is { } skill)
        {
            aimingSlot = null;
            var aim = Clamp(ScreenToWorld(mouse, camera));
            Send(new() { Type = "cast", SkillId = skill.Id, X = aim.X, Z = aim.Y + up });
            return true;
        }
        return false;
    }
}
