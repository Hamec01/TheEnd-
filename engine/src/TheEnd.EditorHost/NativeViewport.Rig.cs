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

    /// <summary>What the character wears now: the hero's equipment from the game, an NPC's weapon from its definition, everything else from the look.</summary>
    private Dictionary<string, string?>? RigOverrides(ChibiRig loaded, ActorState actor, CharacterDefinition character, ProjectDocument project)
    {
        string? Visual(string? itemId) => itemId is null ? null : project.Items.FirstOrDefault(i => i.Id == itemId)?.VisualModuleId;
        Dictionary<string, string?>? overrides = null;
        void Wear(string? module) { if (module is not null && loaded.Modules.TryGetValue(module, out var known)) (overrides ??= [])[known.Slot] = module; }
        if (actor.Id == TheEnd.Runtime.Gameplay.GameWorld.PlayerId && playWorld is { } world)
        {
            if (world.EquippedWeaponId is null) (overrides ??= [])["token_main"] = null;
            Wear(Visual(world.EquippedWeaponId)); Wear(Visual(world.EquippedArmorId));
        }
        else Wear(Visual(character.WeaponItemId));
        // Clothes from the character's shared variation instance; the weapon above still wins over its hands slot.
        if (Variations.LookOf(project, character) is { } variant)
            foreach (var module in variant.Modules.Values)
                if (loaded.Modules.TryGetValue(module, out var known) && !(overrides?.ContainsKey(known.Slot) ?? false)) (overrides ??= [])[known.Slot] = module;
        return overrides;
    }

    private bool DrawRig(string lookId, ActorState actor, CharacterDefinition character, ProjectDocument project, XPoint position)
    {
        if (play is not { } attachment || RigFor(attachment) is not { } loaded || !loaded.Looks.TryGetValue(lookId, out var look)) return false;
        var overrides = RigOverrides(loaded, actor, character, project);
        var main = overrides is not null && overrides.TryGetValue("token_main", out var held) ? held : look.Slots.GetValueOrDefault("token_main");
        var now = DateTime.UtcNow;
        var (name, started) = ChooseClip(actor, character, project, now, loaded.AttackClip(look.Age, main, "sword_attack"));
        if ((loaded.Clip(look.Age, name) ?? loaded.Clip(look.Age, "idle")) is not { } clip) return false;
        var elapsed = (now - started).TotalMilliseconds;
        // Attack clips are long; compressed to the gameplay action so the swing lands with the hit.
        if (actor.Action is "windup" or "active" or "recovery") elapsed *= 1.6;
        var quads = loaded.Compose(lookId, overrides, clip, ChibiRig.FrameAt(clip, elapsed));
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
