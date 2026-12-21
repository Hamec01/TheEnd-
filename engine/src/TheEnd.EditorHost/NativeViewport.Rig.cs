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
            rigTextures.Clear();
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
        var now = DateTime.UtcNow;
        var (name, started) = ChooseClip(actor, character, project, now, loaded.AttackClip(look.Age, main, "sword_attack"));
        if ((loaded.Clip(look.Age, name) ?? loaded.Clip(look.Age, "idle")) is not { } clip) return false;
        var elapsed = (now - started).TotalMilliseconds;
        // A blade blow: the clip follows the blow's phases from the game, so the swing on screen lands when the blade is active.
        if (playWorld is { } w && TheEnd.Runtime.Gameplay.MeleeView.Current(project, w, actor) is { } blow)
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
        foreach (var quad in quads)
        {
            if (RigTexture(attachment, quad.Texture) is not { } texture) continue;
            var sprite = ChibiRig.ToSprite(quad, left);
            batch!.Draw(texture, position + new XPoint((float)sprite.X, (float)sprite.Y) * unit, new XRectangle(quad.SourceX, quad.SourceY, quad.SourceWidth, quad.SourceHeight), tint, (float)sprite.Rotation,
                XPoint.Zero, new XPoint((float)sprite.ScaleX, (float)sprite.ScaleY) * unit, sprite.FlipHorizontally ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        }
        return true;
    }
}
