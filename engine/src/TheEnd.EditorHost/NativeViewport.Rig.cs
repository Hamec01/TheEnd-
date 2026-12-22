using System.IO;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>Draws characters assembled from the modular Composer pack. The pack comes from the published package, so the game does not need Composer.</summary>
public sealed partial class NativeViewport
{
    private ChibiRig? rig;
    private Task? rigLoading;
    private string? rigPackageId;
    private readonly Dictionary<string, Texture2D> rigTextures = [];
    private readonly HashSet<string> rigTexturesLoading = [];

    private ChibiRig? RigFor(PlayAttachment attachment)
    {
        if (rigPackageId != attachment.Package.Id)
        {
            rigPackageId = attachment.Package.Id; rig = null; rigTexturesLoading.Clear();
            foreach (var texture in rigTextures.Values) texture.Dispose();
            rigTextures.Clear(); grips.Clear();
            var ages = attachment.Package.Project.Characters.Select(c => ChibiRig.LookOf(c.MotionSet)).OfType<string>().ToList();
            var packageId = attachment.Package.Id;
            rigLoading = Task.Run(() =>
            {
                try
                {
                    var loaded = attachment.Sessions.LoadRig(attachment.Package);
                    // Parsing poses takes a moment: done here, before the first frame needs them.
                    foreach (var look in ages) if (loaded?.Looks.TryGetValue(look, out var known) == true) _ = loaded.Clip(known.Age, "idle");
                    return loaded;
                }
                catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or KeyNotFoundException or FormatException) { return null; }
            }).ContinueWith(task => { if (rigPackageId == packageId) rig = task.Result; }, TaskScheduler.FromCurrentSynchronizationContext());
        }
        return rig;
    }

    private Texture2D? RigTexture(PlayAttachment attachment, string path)
    {
        if (rigTextures.TryGetValue(path, out var ready)) return ready;
        if (rigTexturesLoading.Add(path)) _ = LoadRigTexture(attachment, path, rigPackageId);
        return null;
    }
    private async Task LoadRigTexture(PlayAttachment attachment, string path, string? packageId)
    {
        try
        {
            if (attachment.Sessions.RigFile(attachment.Package, path) is not { } file) return;
            var bytes = await File.ReadAllBytesAsync(file);
            if (device is null || device.IsDisposed || rigPackageId != packageId) return;
            using var stream = new MemoryStream(bytes);
            rigTextures[path] = Texture2D.FromStream(device, stream);
            renderDirty = true;
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or NotSupportedException) { }
    }

    /// <summary>What an NPC wears does not change during a session: worked out once per character, with its key for the frame cache.</summary>
    private readonly Dictionary<string, (Dictionary<string, string?>? Overrides, string Key)> npcWear = [];
    private ProjectDocument? npcWearOf;
    private (Dictionary<string, string?>? Overrides, string Key) RigOverrides(ChibiRig loaded, ActorState actor, CharacterDefinition character, ProjectDocument project)
    {
        var player = actor.Id == TheEnd.Runtime.Gameplay.GameWorld.PlayerId && playWorld is not null;
        if (player)
        {
            var w = playWorld!; var worn = RigWear.Overrides(loaded, project, character, true, new(w.EquippedWeaponId, w.EquippedOffHandId, w.EquippedArmorId, w.EquippedHeadId, w.CombatMode));
            return (worn, ChibiRig.WornKey(worn));
        }
        if (!ReferenceEquals(npcWearOf, project)) { npcWearOf = project; npcWear.Clear(); }
        if (!npcWear.TryGetValue(character.Id, out var known))
        {
            var worn = RigWear.Overrides(loaded, project, character, false);
            npcWear[character.Id] = known = (worn, ChibiRig.WornKey(worn));
        }
        return known;
    }

    private bool DrawRig(string lookId, ActorState actor, CharacterDefinition character, ProjectDocument project, XPoint position)
    {
        if (play is not { } attachment || RigFor(attachment) is not { } loaded || !loaded.Looks.TryGetValue(lookId, out var look)) return false;
        var (overrides, wornKey) = RigOverrides(loaded, actor, character, project);
        var main = overrides is not null && overrides.TryGetValue("token_main", out var held) ? held : look.Slots.GetValueOrDefault("token_main");
        // During a blade blow the weapon leaves the side-view picture and is drawn where the game's blade is (DrawWielded): what is seen is what hits.
        // The dead let go of what they held: no weapon standing upright beside a body.
        if (actor.Action == "dead" && main is not null)
        {
            overrides = new Dictionary<string, string?>(overrides ?? new Dictionary<string, string?>()) { ["token_main"] = null, ["token_off"] = null };
            wornKey += ";dead"; main = null;
        }
        var blow = playWorld is { } fighting ? TheEnd.Runtime.Gameplay.MeleeView.Current(project, fighting, actor) : null;
        RigModule? wielded = null;
        var raised = actor.Action == "guard";
        // A guard with a shield puts the shield forward, towards the blow; the weapon stays where it is held.
        var off = overrides is not null && overrides.TryGetValue("token_off", out var carried) ? carried : look.Slots.GetValueOrDefault("token_off");
        if (raised && off is not null && loaded.Modules.TryGetValue(off, out var shieldModule) && shieldModule.Category == "shield")
        {
            wielded = shieldModule;
            overrides = new Dictionary<string, string?>(overrides ?? new Dictionary<string, string?>()) { ["token_off"] = null };
            wornKey += ";shield";
        }
        else if ((blow is not null || raised) && main is not null && loaded.Modules.TryGetValue(main, out var weaponModule) && weaponModule.Local is not null)
        {
            wielded = weaponModule;
            overrides = new Dictionary<string, string?>(overrides ?? new Dictionary<string, string?>()) { ["token_main"] = null };
            wornKey += ";blow";
        }
        var now = DateTime.UtcNow;
        var (name, started) = ChooseClip(actor, character, project, now, loaded.AttackClip(look.Age, main, "sword_attack"));
        if ((loaded.Clip(look.Age, name) ?? loaded.Clip(look.Age, "idle")) is not { } clip) return false;
        var elapsed = (now - started).TotalMilliseconds;
        // A blade blow: the clip follows the blow's phases from the game, so the swing on screen lands when the blade is active.
        if (blow is not null)
            elapsed = TheEnd.Runtime.Gameplay.MeleeView.ClipProgress(blow, actor.Action, actor.ActionTime) * clip.DurationMs * .999;
        // Skill clips are long; compressed to the cast so the gesture lands with the release.
        else if (actor.Action is "windup" or "active" or "recovery") elapsed *= 1.6;
        var quads = loaded.ComposeCached(lookId, overrides, clip, ChibiRig.FrameAt(clip, elapsed), wornKey);
        var left = DrawnLeft(actor);
        var tint = character.Tint is { Length: 7 } hex ? new XColor(Convert.ToInt32(hex[1..3], 16), Convert.ToInt32(hex[3..5], 16), Convert.ToInt32(hex[5..7], 16)) : XColor.White;
        if (actor.Action == "windup" && actor.Team == "hostile") tint = XColor.Lerp(tint, new XColor(255, 90, 90), .45f);
        if (actor.Action == "dead") tint = XColor.Lerp(tint, new XColor(120, 120, 120), .35f);
        // Nothing until the head is ready: the stand-in token is better than a headless body.
        var ready = quads.All(q => q.Module != "head" || RigTexture(attachment, q.Texture) is not null);
        if (!ready) return false;
        const float unit = (float)(1 / WorldLaw.ComposerUnitsPerMetre);
        // A weapon held away from the camera is behind the body: drawn first, the figure covers it. One held towards the camera is drawn after
        // every figure, so a blade crossing an enemy is seen over it.
        var behind = wielded is not null && (raised ? (actor.AttackFacingZ ?? actor.FacingZ) < -.2 : blow is not null && WieldedHandZ(actor, blow) < actor.Z);
        if (behind) DrawWielded(attachment, loaded, wielded!, blow, actor, position, tint);
        foreach (var quad in quads)
        {
            if (RigTexture(attachment, quad.Texture) is not { } texture) continue;
            var sprite = ChibiRig.ToSprite(quad, left);
            batch!.Draw(texture, position + new XPoint((float)sprite.X, (float)sprite.Y) * unit, new XRectangle(quad.SourceX, quad.SourceY, quad.SourceWidth, quad.SourceHeight), tint, (float)sprite.Rotation,
                XPoint.Zero, new XPoint((float)sprite.ScaleX, (float)sprite.ScaleY) * unit, sprite.FlipHorizontally ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        }
        if (wielded is not null && !behind) wieldedLater.Add(() => DrawWielded(attachment, loaded, wielded, blow, actor, position, tint));
        return true;
    }

    /// <summary>How high above the feet the hands are drawn: the blade is the game's ground segment lifted to the chest, so it crosses a body where it hits it.</summary>
    private const float HandHeight = .62f;
    /// <summary>Weapons in mid-blow, drawn after every figure: a blade crossing an enemy must be seen over it, not hidden behind it.</summary>
    private readonly List<Action> wieldedLater = [];

    /// <summary>
    /// The weapon in a fist, laid along the game's blade: from the hand to the tip of the reach, turned as the blade turns. Raised at the
    /// start of the swing while the blow is prepared, sweeping while it is active, resting at the end while recovering. The swept ground
    /// glows behind it during the active part, so the path of the blow is seen.
    /// </summary>
    private void DrawWielded(PlayAttachment attachment, ChibiRig loaded, RigModule weapon, AttackDefinition? attack, ActorState actor, XPoint feet, XColor tint)
    {
        var (fx, fz) = (actor.AttackFacingX ?? actor.FacingX, actor.AttackFacingZ ?? actor.FacingZ);
        if (attack is null && weapon.Category == "shield") { DrawShieldForward(attachment, loaded, weapon, feet, fx, fz, tint); return; }
        if (attack is null) { DrawGuard(attachment, loaded, weapon, feet, fx, fz, tint); return; }
        var progress = actor.Action switch { "windup" => 0, "active" => Math.Clamp(actor.ActionTime / Math.Max(.001, attack.ActiveMs / 1000), 0, 1), _ => 1 };
        var lift = new XPoint(0, -HandHeight);
        if (actor.Action == "active")
            for (var i = 0; i < 10; i++)
            {
                var trail = TheEnd.Runtime.Gameplay.MeleeTrace.At(actor.X, actor.Z, fx, fz, attack, progress * i / 10);
                DrawLine(new XPoint((float)trail.Ax, (float)trail.Az) + lift, new XPoint((float)trail.Bx, (float)trail.Bz) + lift, .06f, new XColor(255, 255, 255) * (.08f + .25f * i / 10));
            }
        var blade = TheEnd.Runtime.Gameplay.MeleeTrace.At(actor.X, actor.Z, fx, fz, attack, progress);
        XPoint hand = new XPoint((float)blade.Ax, (float)blade.Az) + lift, tip = new XPoint((float)blade.Bx, (float)blade.Bz) + lift;
        DrawHeld(attachment, loaded, weapon, hand, tip - hand, (tip - hand).Length(), tint);
    }

    /// <summary>
    /// The guard: the weapon held across in front, towards where the guard faces, its tip up and to the side. Not the game's blade (a guard
    /// strikes nothing): its own length, as drawn.
    /// </summary>
    private void DrawGuard(PlayAttachment attachment, ChibiRig loaded, RigModule weapon, XPoint feet, double fx, double fz, XColor tint)
    {
        var facing = new XPoint((float)fx, (float)fz);
        var hand = feet + facing * (float)TheEnd.Runtime.Gameplay.MeleeTrace.Hand + new XPoint(0, -HandHeight);
        var side = new XPoint(-facing.Y, facing.X); if (side.Y > 0 || Math.Abs(side.Y) < 1e-3 && fx < 0) side = -side;
        var along = XPoint.Normalize(side + new XPoint(0, -.9f) + facing * .25f);
        DrawHeld(attachment, loaded, weapon, hand, along, null, tint);
    }

    /// <summary>
    /// A shield put forward in a block: its face towards where the guard looks, out at arm's reach and up at the chest, a little larger than
    /// carried (it is nearer the eye and covers the body). Seen from the side it narrows, as a disc turned edge-on would.
    /// </summary>
    private void DrawShieldForward(PlayAttachment attachment, ChibiRig loaded, RigModule shield, XPoint feet, double fx, double fz, XColor tint)
    {
        if (RigTexture(attachment, loaded.AtlasFile(shield.Atlas)) is not { } texture) return;
        var facing = new XPoint((float)fx, (float)fz);
        var centre = feet + facing * ((float)TheEnd.Runtime.Gameplay.MeleeTrace.Hand + .12f) + new XPoint(0, -HandHeight + .08f);
        var size = (float)(shield.Size[0] / WorldLaw.ComposerUnitsPerMetre) * 1.15f;
        var across = .55f + .45f * Math.Abs(facing.Y);
        var rect = new XRectangle(shield.Rect[0], shield.Rect[1], shield.Rect[2], shield.Rect[3]);
        batch!.Draw(texture, centre, rect, tint, 0, new XPoint(rect.Width / 2f, rect.Height / 2f), new XPoint(size * across / rect.Width, size / rect.Height),
            fx < 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
    }

    /// <summary>A weapon in its fists: the grip at <paramref name="hand"/>, pointing along <paramref name="along"/>, as long as asked or as drawn.</summary>
    private void DrawHeld(PlayAttachment attachment, ChibiRig loaded, RigModule weapon, XPoint hand, XPoint along, float? reach, XColor tint)
    {
        along = along.LengthSquared() > 1e-6 ? XPoint.Normalize(along) : new XPoint(0, -1);
        var length = Math.Max(.05f, reach ?? 1f); var tip = hand + along * length;
        var second = (XPoint?)null;
        if (RigTexture(attachment, loaded.AtlasFile(weapon.Atlas)) is { } texture)
        {
            // The weapon is drawn upright in its picture: its grip goes in the fist, its top points along the blade, scaled to the reach.
            var (grip, top, otherHand) = GripOf(texture, weapon);
            // As drawn: the module's size in the pack, Composer units of 1 cm.
            var scale = reach is null ? (float)(weapon.Size[1] / weapon.Rect[3] / TheEnd.Runtime.Library.WorldLaw.ComposerUnitsPerMetre) : length / Math.Max(1, grip.Y - top);
            var angle = (float)Math.Atan2(along.Y, along.X) + (float)(Math.PI / 2);
            batch!.Draw(texture, hand, new XRectangle(weapon.Rect[0], weapon.Rect[1], weapon.Rect[2], weapon.Rect[3]), tint, angle, grip, new XPoint(scale), SpriteEffects.None, 0);
            if (weapon.TwoHanded) second = hand + along * (grip.Y - otherHand) * scale;
        }
        else DrawLine(hand, tip, .07f, new XColor(210, 215, 225));
        // The fists holding it, on the handle: the hands only, no arms. A two-handed weapon is held by both, the second a little up the handle.
        foreach (var fist in second is { } up ? new[] { up, hand } : [hand])
        {
            batch!.Draw(circle!, fist, null, new XColor(70, 45, 30), 0, new XPoint(CircleSize / 2f), new XPoint(.2f / CircleSize), SpriteEffects.None, 0);
            batch!.Draw(circle!, fist, null, XColor.Lerp(new XColor(236, 196, 156), tint, .15f), 0, new XPoint(CircleSize / 2f), new XPoint(.15f / CircleSize), SpriteEffects.None, 0);
        }
    }

    private static double WieldedHandZ(ActorState actor, AttackDefinition attack)
    {
        var progress = actor.Action switch { "windup" => 0, "active" => Math.Clamp(actor.ActionTime / Math.Max(.001, attack.ActiveMs / 1000), 0, 1), _ => 1 };
        return TheEnd.Runtime.Gameplay.MeleeTrace.At(actor.X, actor.Z, actor.AttackFacingX ?? actor.FacingX, actor.AttackFacingZ ?? actor.FacingZ, attack, progress).Az - .05;
    }

    /// <summary>
    /// Where a weapon's picture is held, in pixels of its cell: the middle of the handle near its lower end (the grip), the top of the drawn
    /// weapon, and where a second hand goes. Found from the picture itself, once per module: the packs' attachment points sit beside the
    /// handle for many axes, so they cannot say where a fist closes.
    /// </summary>
    private (XPoint Grip, float Top, float OtherHand) GripOf(Texture2D texture, RigModule weapon)
    {
        if (grips.TryGetValue(weapon.Id, out var known)) return known;
        int w = weapon.Rect[2], h = weapon.Rect[3];
        var pixels = new XColor[w * h];
        texture.GetData(0, new XRectangle(weapon.Rect[0], weapon.Rect[1], w, h), pixels, 0, pixels.Length);
        bool Solid(int x, int y) => pixels[y * w + x].A > 100;
        int top = 0, bottom = h - 1;
        while (top < h - 1 && !Enumerable.Range(0, w).Any(x => Solid(x, top))) top++;
        while (bottom > top && !Enumerable.Range(0, w).Any(x => Solid(x, bottom))) bottom--;
        // The handle is the narrow part at the bottom: the fist closes a little above its end, round the middle of what is drawn there.
        float Middle(int y)
        {
            var xs = Enumerable.Range(0, w).Where(x => Solid(x, y)).ToList();
            return xs.Count == 0 ? w / 2f : (xs.Min() + xs.Max()) / 2f;
        }
        var height = bottom - top;
        var gripY = bottom - height * .1f;
        var made = (new XPoint(Middle((int)gripY), gripY), (float)top, bottom - height * .28f);
        grips[weapon.Id] = made;
        return made;
    }
    private readonly Dictionary<string, (XPoint Grip, float Top, float OtherHand)> grips = [];
}
