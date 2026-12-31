using System.IO;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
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

    /// <summary>Pictures of the game's items, for its windows.</summary>
    public ItemPictures ItemPictures => itemPictures ??= new(item =>
    {
        if (play is not { } attachment) return null;
        // What people make themselves has its picture with the field.
        if (item is { IconAssetId: null, PictureId: null } && Goods.PictureOf(item.Id) is { } goods && Goods.FileOf(goods) is { } made) return (made, new ItemPicture(null, null, null));
        if (item is { IconAssetId: null, PictureId: null } && Potions.FileOf(item.Id) is { } flask) return (flask, new ItemPicture(null, null, null));
        if (item is { IconAssetId: null, PictureId: null } && Books.IconOf(item.Id) is { } cover) return (cover, new ItemPicture(null, null, null));
        // A horse and what it wears: the first of its strips.
        if (item is { IconAssetId: null, PictureId: null } && Stables.PictureOf(item.Id) is { } horse && Stables.FileOf(horse) is var strip && File.Exists(strip)) return (strip, new ItemPicture(null, null, [70, 4, 380, 340]));
        // Gloves are a pair of the very hands they give.
        if (item.IconAssetId is null && item.HandsLook is { } look && TheEnd.Runtime.Gameplay.EquipmentSlots.Of(item) == TheEnd.Runtime.Gameplay.EquipmentSlots.Hands && Path.Combine(AppContext.BaseDirectory, "asset-packs", "inventory-v1", $"gloves_{look}.png") is var pair && File.Exists(pair)) return (pair, new ItemPicture(null, null, null));
        if (ItemPicture.Of(attachment.Project, RigFor(attachment), item) is not { } picture)
            // A material: its picture from the library, packed with the game. Until it is drawn there is a sign instead.
            return attachment.Package.Visuals.FirstOrDefault(v => v.EntryId == item.PictureId) is { } drawn && attachment.Sessions.VisualFile(drawn.Image) is { } packed ? (packed, new ItemPicture(null, null, [(int)drawn.X, (int)drawn.Y, (int)drawn.Width, (int)drawn.Height])) : null;
        var file = picture.Icon is { } icon ? attachment.Sessions.VisualFile(icon) : (SmithPictures.FileOf(picture.RigFile!) ?? attachment.Sessions.RigFile(attachment.Package, picture.RigFile!));
        return file is null ? null : (file, picture);
    });
    private ItemPictures? itemPictures;

    private ChibiRig? RigFor(PlayAttachment attachment)
    {
        if (rigPackageId != attachment.Package.Id)
        {
            rigPackageId = attachment.Package.Id; rig = null; rigTexturesLoading.Clear();
            foreach (var texture in rigTextures.Values) texture.Dispose();
            rigTextures.Clear(); grips.Clear(); ClearBows(); arrowModule = null;
            foreach (var texture in rigUploading.Values) texture.Dispose();
            rigUploading.Clear();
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

    /// <summary>The look of this very person, when the package has it; else that of the character.</summary>
    private string? LookIdOf(ActorState actor, CharacterDefinition character) => actor.Look is { } own && (rig is null || rig.Looks.ContainsKey(own)) ? own : ChibiRig.LookOf(character.MotionSet);
    private bool DrawRig(string lookId, ActorState actor, CharacterDefinition character, ProjectDocument project, XPoint position)
    {
        if (play is not { } attachment || RigFor(attachment) is not { } loaded || !loaded.Looks.TryGetValue(lookId, out var look)) return false;
        var (overrides, wornKey) = RigOverrides(loaded, actor, character, project);
        var main = overrides is not null && overrides.TryGetValue("token_main", out var held) ? held : look.Slots.GetValueOrDefault("token_main");
        // In the field: the hoe, the bag or the scythe instead of what is usually held.
        var fields = AtFieldWork(actor); var bundled = actor.Action == "idle" && actor.Work == TheEnd.Runtime.Gameplay.GameWorld.CarriesSheaves && actor.Load > 0 || actor.Action == "idle" && actor.Work == TheEnd.Runtime.Gameplay.GameWorld.Hauls && actor.LoadItem is not null; var tool = ToolCarried(actor);
        if (fields || bundled || tool is not null)
        {
            main = fields || bundled ? null : tool; overrides = new Dictionary<string, string?>(overrides ?? new Dictionary<string, string?>()) { ["token_main"] = main, ["token_off"] = null }; wornKey += ";field:" + main;
        }
        // Asleep nothing is held, and in a brawl with fists nothing is taken up.
        if ((actor.Gesture == SleepsInBed || actor.BareHands == true) && main is not null) { overrides = new Dictionary<string, string?>(overrides ?? new Dictionary<string, string?>()) { ["token_main"] = null, ["token_off"] = null }; wornKey += ";bare"; main = null; }
        // During a blade blow the weapon leaves the side-view picture and is drawn where the game's blade is (DrawWielded): what is seen is what hits.
        // The dead let go of what they held: no weapon standing upright beside a body.
        if (actor.Action == "dead" && main is not null)
        {
            overrides = new Dictionary<string, string?>(overrides ?? new Dictionary<string, string?>()) { ["token_main"] = null, ["token_off"] = null };
            wornKey += ";dead"; main = null;
        }
        var blow = playWorld is { } fighting ? TheEnd.Runtime.Gameplay.MeleeView.Current(project, fighting, actor) : null;
        RigModule? wielded = null;
        var bash = BashOf(actor, project); var raised = actor.Action == "guard" || bash is not null;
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
        // A leap swings the weapon its own way, not along the blade of a blow.
        RigModule? leapt = null; var leap = LeapOf(actor, project);
        if (leap is not null && main is not null && loaded.Modules.TryGetValue(main, out var swung) && swung.Local is not null)
        {
            leapt = swung; overrides = new Dictionary<string, string?>(overrides ?? new Dictionary<string, string?>()) { ["token_main"] = null }; wornKey += ";blow";
        }
        // The stabs of the blow of Artalon have no movement of their own yet: the spear leaves the figure and is drawn thrusting.
        var slam = SlamOf(actor, project); RigModule? stabs = null; var stab = slam is not null && loaded.Clip(look.Age, "artalon_flurry") is null ? StabOf(actor) : null;
        if (stab is not null && main is not null && loaded.Modules.TryGetValue(main, out var spear) && spear.Local is not null)
        {
            stabs = spear; overrides = new Dictionary<string, string?>(overrides ?? new Dictionary<string, string?>()) { ["token_main"] = null }; wornKey += ";blow";
        }
        var now = DateTime.UtcNow;
        var (name, started) = ChooseClip(actor, character, project, now, loaded.AttackClip(look.Age, main, "sword_attack"));
        if ((loaded.Clip(look.Age, name) ?? loaded.Clip(look.Age, "idle")) is not { } clip) return false;
        var elapsed = (now - started).TotalMilliseconds;
        // A blade blow: the clip follows the blow's phases from the game, so the swing on screen lands when the blade is active.
        if (blow is not null && WhirlOf(actor, project) is null)
            elapsed = TheEnd.Runtime.Gameplay.MeleeView.ClipProgress(blow, actor.Action, actor.ActionTime) * clip.DurationMs * .999;
        // Skill clips are long; compressed to the cast so the gesture lands with the release.
        else if (actor.Action is "windup" or "active" or "recovery") elapsed *= 1.6;
        else if (name == "walk" && actor.Id == TheEnd.Runtime.Gameplay.GameWorld.PlayerId && playWorld?.Sneaking == true) elapsed *= TheEnd.Runtime.Gameplay.GameWorld.SneakPace;
        // The carpenter at work: the body bends to the hammer, both by the same clock.
        float? stroke = actor.Mends is not null && actor.Action == "idle" && !actor.Moving ? StrokeOf(actor.Id) : null;
        if (stroke is { } blowing && loaded.Clip(look.Age, "anvil_hammer") is { } bending) { clip = bending; elapsed = blowing * bending.DurationMs * .999; }
        else if (fields && loaded.Clip(look.Age, FieldMotion.ClipOf(actor.Work)!) is { } tilling) { clip = tilling; elapsed = FieldMotion.StrokeAt(actor.Work, actor.WorkShare ?? 0).Share * tilling.DurationMs * .999; }
        else if (bundled && actor.Moving && loaded.Clip(look.Age, "carry") is { } bearing) clip = bearing;
        if (slam is not null && SlamClip(loaded, look.Age, actor, slam) is { } blowClip) (clip, elapsed) = blowClip;
        if (actor.Gesture is GameWorld.Hanged or SleepsInBed) { clip = StillClip(clip); elapsed = 0; }
        var frame = ChibiRig.FrameAt(clip, elapsed); var talks = actor.Action == "idle" ? FaceInTalk(actor) : null; if (talks is { } showing) clip = WithFace(clip, showing.Face);
        var quads = loaded.ComposeCached(lookId, overrides, clip, frame, wornKey);
        var left = DrawnLeft(actor);
        var tint = character.Tint is { Length: 7 } hex ? new XColor(Convert.ToInt32(hex[1..3], 16), Convert.ToInt32(hex[3..5], 16), Convert.ToInt32(hex[5..7], 16)) : XColor.White;
        if (actor.Action == "windup" && actor.Team == "hostile" && ShowsZones) tint = XColor.Lerp(tint, new XColor(255, 90, 90), .45f);
        if (actor.Action == "dead") tint = XColor.Lerp(tint, new XColor(120, 120, 120), .35f);
        tint = Rotten(tint, actor);
        var pose = feel.PoseOf(actor, feelNow); tint = Hurt(tint, pose); var lean = (float)pose.Lean + LungeLean(actor, project, blow) + SaddleLean(actor);
        // The body goes into the blow: back with the weapon, then after it.
        position += new XPoint((float)pose.Shiver, 0);
        if (blow is not null && GatheredOf(actor, project) is null)
        {
            var (toX, toZ) = ((float)(actor.AttackFacingX ?? actor.FacingX), (float)(actor.AttackFacingZ ?? actor.FacingZ)); var swing = TheEnd.Runtime.Gameplay.MeleeView.SwingOf(blow, actor.Action, actor.ActionTime, actor.StoppedAt is not null);
            lean += (float)swing.Lean * toX; position += new XPoint(toX, toZ) * (float)swing.Step;
        }
        // A shield thrown forward: drawn back first, then out at full arm and back, the body a little after it.
        var recoil = (float)pose.Recoil; if (bash is not null) { var thrust = Thrust(actor, bash); recoil -= thrust * .62f; position += new XPoint((float)(actor.AttackFacingX ?? actor.FacingX), (float)(actor.AttackFacingZ ?? actor.FacingZ)) * thrust * .22f; }
        if (actor.Gesture == GameWorld.Hanged) (position, lean) = OnRope(actor, position, project);
        if (talks is { } feels && !actor.Moving) { var sway = Emotions.Sway(feels.Emotion, feels.Seconds); position += new XPoint((float)sway.X, -(float)sway.Up); lean += (float)sway.Lean * (left ? -1 : 1); }
        // Nothing until the head is ready: the stand-in token is better than a headless body.
        var ready = quads.All(q => q.Module != "head" || RigTexture(attachment, q.Texture) is not null);
        if (!ready) return false;
        const float unit = (float)(1 / WorldLaw.ComposerUnitsPerMetre);
        // A weapon held away from the camera is behind the body: drawn first, the figure covers it. One held towards the camera is drawn after
        // every figure, so a blade crossing an enemy is seen over it.
        var behind = wielded is not null && (raised ? (actor.AttackFacingZ ?? actor.FacingZ) < -.2 : blow is not null && (blow.Type == TheEnd.Runtime.Gameplay.GameWorld.Shot ? (actor.AttackFacingZ ?? actor.FacingZ) < -.6 : WieldedHandZ(actor, blow) < actor.Z));
        var glove = actor.Id == playWorld?.PlayerId ? RigWear.Glove(project, playWorld.EquippedArmorId, playWorld.EquippedHandsId)
            : character.WornItemIds.Count > 0 ? character.WornItemIds.Select(id => RigWear.Glove(project, null, id)).FirstOrDefault(g => g is not null) ?? character.WornItemIds.Select(id => RigWear.Glove(project, id)).FirstOrDefault(g => g is not null) : null;
        var hands = HandsOf(look.Skin, glove, position, left) with { Girth = ChibiRig.WidthOf(character.Girth ?? look.Girth), Stature = character.Stature ?? look.Stature }; var carries = actor.Id == playWorld?.PlayerId && playWorld.Carrying is not null; if (carries) raisedHands = (hands, tint);
        if (behind) DrawWielded(attachment, loaded, wielded!, blow, actor, position, tint, recoil, hands);
        // What is carried is drawn in the hands (DrawRestingHands), not where the pack hangs it beside the body.
        RigModule? InHand(string? id) => id is not null && loaded.Modules.TryGetValue(id, out var known) && known.Local is not null ? known : null;
        var inMain = InHand(main); var inOff = inMain?.TwoHanded == true ? null : InHand(off);
        DrawSheaves(actor, position, tint, hands, lean, front: false);
        var marked = feel.Body.Any(actor.Id); bool IsChest(in RigQuad quad) => quad.Module == "body" || loaded.Modules.TryGetValue(quad.Module, out var part) && part.Slot == "token_torso";
        foreach (var quad in quads)
        {
            if (actor.Action != "dead" && (quad.Module == inMain?.Id || quad.Module == inOff?.Id && inOff!.Category != "shield")) continue;
            if (RigTexture(attachment, quad.Texture) is not { } texture) continue;
            var sprite = ChibiRig.ToSprite(quad, left);
            batch!.Draw(texture, position + Turn(new XPoint((float)sprite.X, (float)sprite.Y) * unit, lean), new XRectangle(quad.SourceX, quad.SourceY, quad.SourceWidth, quad.SourceHeight), tint, (float)sprite.Rotation + lean,
                XPoint.Zero, new XPoint((float)sprite.ScaleX, (float)sprite.ScaleY) * unit, sprite.FlipHorizontally ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
            if (!marked) continue;
            if (quad.Module == "head") DrawWounds(actor.Id, quad, true, left, position, lean, tint, quads.Any(q => q.Module == ChibiRig.UnderHead));
            else if (IsChest(quad)) DrawWounds(actor.Id, quad, false, left, position, lean, tint);
        }
        if (actor.Gesture == GameWorld.Hanged) { XPoint Beside(float x) => position + Turn(new XPoint(x, -.42f), lean); DrawHand(hands, Relaxed, Beside(-.42f), tint, second: true); DrawHand(hands, Relaxed, Beside(.42f), tint); }
        if (fields) DrawFieldWork(attachment, loaded, actor, position, tint, hands, lean);
        else if (bundled && actor.LoadItem is not null) DrawBurden(actor, position, tint, hands, lean);
        else if (bundled) DrawSheaves(actor, position, tint, hands, lean, front: true);
        else if (TavernMotion.Is(actor.Gesture) && actor.Action == "idle" && !actor.Moving) DrawGuest(actor, position, tint, hands);
        else if (actor.Action != "dead" && !carries) DrawRestingHands(attachment, loaded, clip, frame, inMain, inOff, wielded ?? leapt ?? stabs, blow, actor, position, tint, hands, lean, stroke);
        if (stabs is not null) wieldedLater.Add(() => DrawStab(attachment, loaded, stabs, actor, stab!.Value, position, tint, hands));
        if (leapt is not null) DrawLeapBlade(attachment, loaded, leapt, actor, leap!, position, tint, hands);
        // Over the hands and what they hold: a hero must see how many arrows stand in whom.
        if (marked) foreach (var quad in quads)
            if (IsChest(quad) || quad.Module == "head" || quad.Module == inOff?.Id && inOff!.Category == "shield") DrawArrowsIn(attachment, loaded, actor.Id, quad, !IsChest(quad) && quad.Module != "head", quad.Module == "head", left, position, lean, tint);
        if (actor.Action == "stagger") { var head = actor.Down == true ? position + new XPoint((DrawnLeft(actor) ? 1 : -1) * .75f, -.95f) : position + Turn(new XPoint(0, -2.25f), lean); wieldedLater.Add(() => DrawFx("stun_stars", actor.ActionTime, head, 0)); }
        if (wielded is not null && !behind) wieldedLater.Add(() => DrawWielded(attachment, loaded, wielded, blow, actor, position, tint, recoil, hands));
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
    private void DrawWielded(PlayAttachment attachment, ChibiRig loaded, RigModule weapon, AttackDefinition? attack, ActorState actor, XPoint feet, XColor tint, float recoil, Hands hands)
    {
        var (fx, fz) = (actor.AttackFacingX ?? actor.FacingX, actor.AttackFacingZ ?? actor.FacingZ);
        // A blow met by the guard knocks it back towards the body; a parry throws it out to meet the blade.
        if (attack is null) feet -= new XPoint((float)fx, (float)fz) * recoil;
        if (bows.TryGetValue(weapon.Id, out var bow) && (attack is null || attack.Type == TheEnd.Runtime.Gameplay.GameWorld.Shot))
        {
            DrawBow(attachment, loaded, weapon, bow, attack, actor, feet, new XPoint((float)fx, (float)fz), tint, hands); return;
        }
        if (attack is null && weapon.Category == "shield") { DrawShieldForward(attachment, loaded, weapon, actor, feet, fx, fz, tint); return; }
        if (attack is null) { DrawGuard(attachment, loaded, weapon, feet, fx, fz, tint, hands); return; }
        var progress = actor.Action switch { "windup" => 0, "active" => Math.Clamp(actor.ActionTime / Math.Max(.001, attack.ActiveMs / 1000), 0, 1), _ => actor.StoppedAt ?? 1 };
        var lift = new XPoint(0, -HandHeight);
        DrawBladeTrail(actor, attack, fx, fz, progress, lift);
        var blade = TheEnd.Runtime.Gameplay.MeleeTrace.At(actor.X, actor.Z, fx, fz, attack, progress);
        XPoint hand = new XPoint((float)blade.Ax, (float)blade.Az) + lift, tip = new XPoint((float)blade.Bx, (float)blade.Bz) + lift;
        if (play is { } known && GatheredOf(actor, known.Project) is null)
        {
            var swing = TheEnd.Runtime.Gameplay.MeleeView.SwingOf(attack, actor.Action, actor.ActionTime, actor.StoppedAt is not null); var middle = new XPoint((float)actor.X, (float)actor.Z) + lift;
            var turn = (float)(swing.Turn * Math.PI / 180) * ((attack.ArcTo ?? 0) < (attack.ArcFrom ?? 0) ? -1 : 1); var along = new XPoint((float)fx, (float)fz) * (float)(swing.Pull + swing.Step);
            hand = middle + Turn(hand - middle, turn) + along; tip = middle + Turn(tip - middle, turn) + along;
            hand = HeldBy(middle + new XPoint((float)fx, (float)fz) * (float)swing.Step, hand, TheEnd.Runtime.Gameplay.MeleeTrace.Hand);
        }
        if (play is { } shown && LungeOf(actor, shown.Project) is { } lunge)
        {
            var drawn = new XPoint((float)fx, (float)fz) * LungePull(actor, lunge, attack); hand += drawn; tip += drawn; hand = HeldBy(new XPoint((float)actor.X, (float)actor.Z) + lift, hand, TheEnd.Runtime.Gameplay.MeleeTrace.LungeHand); DrawLungeStreaks(actor, attack, hand, tip);
        }
        // The strength is gathered: the raised weapon trembles, and a glint flashes near its point at that very moment.
        var full = play is { } on && GatheredOf(actor, on.Project) is { } gathered ? TheEnd.Runtime.Gameplay.SkillBlow.FullSeconds(gathered) : TheEnd.Runtime.Gameplay.GameWorld.HeavyAt(attack);
        if (actor.Action == "windup" && actor.Heavy == true) { var tremble = new XPoint(MathF.Sin((float)actor.ActionTime * 90) * .012f, 0); hand += tremble; tip += tremble; }
        DrawHeld(attachment, loaded, weapon, hand, tip - hand, (tip - hand).Length(), tint, hands);
        if (actor.Action == "windup" && actor.Heavy == true) DrawFx("charge_glint", Math.Max(0, actor.ActionTime - full), XPoint.Lerp(hand, tip, .8f), 0, 1.2f, .08);
    }

    /// <summary>
    /// The guard: the weapon held across in front, towards where the guard faces, its tip up and to the side. Not the game's blade (a guard
    /// strikes nothing): its own length, as drawn.
    /// </summary>
    private void DrawGuard(PlayAttachment attachment, ChibiRig loaded, RigModule weapon, XPoint feet, double fx, double fz, XColor tint, Hands hands)
    {
        var facing = new XPoint((float)fx, (float)fz);
        var hand = feet + facing * (float)TheEnd.Runtime.Gameplay.MeleeTrace.Hand + new XPoint(0, -HandHeight);
        var side = new XPoint(-facing.Y, facing.X); if (side.Y > 0 || Math.Abs(side.Y) < 1e-3 && fx < 0) side = -side;
        var along = XPoint.Normalize(side + new XPoint(0, -.9f) + facing * .25f);
        DrawHeld(attachment, loaded, weapon, hand, along, null, tint, hands);
    }

    /// <summary>
    /// A shield put forward in a block: its face towards where the guard looks, out at arm's reach and up at the chest, a little larger than
    /// carried (it is nearer the eye and covers the body). Seen from the side it narrows, as a disc turned edge-on would.
    /// </summary>
    private void DrawShieldForward(PlayAttachment attachment, ChibiRig loaded, RigModule shield, ActorState actor, XPoint feet, double fx, double fz, XColor tint)
    {
        if (RigTexture(attachment, loaded.AtlasFile(shield.Atlas)) is not { } texture) return;
        var facing = new XPoint((float)fx, (float)fz);
        var centre = feet + facing * ((float)TheEnd.Runtime.Gameplay.MeleeTrace.Hand + .12f) + new XPoint(0, -HandHeight + .08f);
        var size = (float)(shield.Size[0] / WorldLaw.ComposerUnitsPerMetre) * 1.15f;
        var across = .55f + .45f * Math.Abs(facing.Y);
        var rect = new XRectangle(shield.Rect[0], shield.Rect[1], shield.Rect[2], shield.Rect[3]);
        batch!.Draw(texture, centre, rect, tint, 0, new XPoint(rect.Width / 2f, rect.Height / 2f), new XPoint(size * across / rect.Width, size / rect.Height),
            fx < 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        // The arrows it has caught move with it.
        var side = fx < 0 ? -1 : 1;
        foreach (var arrow in feel.Body.Arrows(actor.Id, feelNow))
            if (arrow.InShield) DrawStuck(attachment, loaded, centre + new XPoint((float)(arrow.U - .5) * size * across * side, (float)(arrow.V - .5) * size), new XPoint((float)arrow.DirX * side, (float)arrow.DirY), tint, (float)arrow.Shown);
    }

    /// <summary>The fist kept by the body by the law of the held weapon; the blade's point stays where the game has it.</summary>
    private static XPoint HeldBy(XPoint middle, XPoint hand, double limit) { var (x, y) = TheEnd.Runtime.Gameplay.MeleeTrace.Held(hand.X - middle.X, hand.Y - middle.Y, limit); return middle + new XPoint((float)x, (float)y); }
    /// <summary>A weapon in its fists: the grip at <paramref name="hand"/>, pointing along <paramref name="along"/>, as long as asked or as drawn.</summary>
    private void DrawHeld(PlayAttachment attachment, ChibiRig loaded, RigModule weapon, XPoint hand, XPoint along, float? reach, XColor tint, Hands hands)
    {
        along = along.LengthSquared() > 1e-6 ? XPoint.Normalize(along) : new XPoint(0, -1);
        var length = Math.Max(.05f, reach ?? 1f); var tip = hand + along * length;
        var second = (XPoint?)null;
        if (RigTexture(attachment, loaded.AtlasFile(weapon.Atlas)) is { } texture)
        {
            // The weapon is drawn upright in its picture: its grip goes in the fist, its top points along the blade, scaled to the reach.
            var (grip, top, otherHand) = GripOf(weapon);
            // As drawn: the module's size in the pack, Composer units of 1 cm.
            var scale = reach is null ? (float)(weapon.Size[1] / weapon.Rect[3] / TheEnd.Runtime.Library.WorldLaw.ComposerUnitsPerMetre) : length / Math.Max(1, grip.Y - top);
            var angle = (float)Math.Atan2(along.Y, along.X) + (float)(Math.PI / 2);
            batch!.Draw(texture, hand, new XRectangle(weapon.Rect[0], weapon.Rect[1], weapon.Rect[2], weapon.Rect[3]), tint, angle, grip, new XPoint(scale), SpriteEffects.None, 0);
            if (weapon.TwoHanded) second = hand + along * (grip.Y - otherHand) * scale;
        }
        else DrawLine(hand, tip, .07f, new XColor(210, 215, 225));
        // The fists holding it, on the handle: the hands only, no arms. A two-handed weapon is held by both, the second a little up the handle.
        if (second is { } up) DrawHand(hands, Grip, up, tint, second: true);
        DrawHand(hands, Grip, hand, tint);
    }
    /// <summary>A plain fist, when the hands' pictures are not at hand.</summary>
    private void DrawFist(XPoint fist, XColor tint)
    {
        batch!.Draw(circle!, fist, null, new XColor(70, 45, 30), 0, new XPoint(CircleSize / 2f), new XPoint(.2f / CircleSize), SpriteEffects.None, 0);
        batch!.Draw(circle!, fist, null, XColor.Lerp(new XColor(236, 196, 156), tint, .15f), 0, new XPoint(CircleSize / 2f), new XPoint(.15f / CircleSize), SpriteEffects.None, 0);
    }

    private static double WieldedHandZ(ActorState actor, AttackDefinition attack)
    {
        var progress = actor.Action switch { "windup" => 0, "active" => Math.Clamp(actor.ActionTime / Math.Max(.001, attack.ActiveMs / 1000), 0, 1), _ => actor.StoppedAt ?? 1 };
        return TheEnd.Runtime.Gameplay.MeleeTrace.At(actor.X, actor.Z, actor.AttackFacingX ?? actor.FacingX, actor.AttackFacingZ ?? actor.FacingZ, attack, progress).Az - .05;
    }
}
