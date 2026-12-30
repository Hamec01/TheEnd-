using System.IO;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>The bar of skills at the bottom of the game: eight places with their buttons, and the skills that work by themselves above them.</summary>
public sealed partial class NativeViewport
{
    /// <summary>The skill chosen in the window of skills: the next button or place gets it.</summary>
    public string? PickedSkill { get; set; }
    private int? barDrag;
    private Dictionary<string, Texture2D>? skillIcons;

    /// <summary>The drawn picture of a skill, when the artist has made one: skill-icons-v1/{icon}.png beside the game.</summary>
    public static string? SkillIconFile(SkillDefinition skill) =>
        (skill.Icon is { Length: > 0 } own ? own : skill.Id) is var icon && Path.Combine(AppContext.BaseDirectory, "asset-packs", "skill-icons-v1", icon + ".png") is var file && File.Exists(file) ? file : null;
    /// <summary>The first letters of a skill's name: stands where its picture will be and the whole name does not fit.</summary>
    public static string SkillLetters(SkillDefinition skill) => string.Concat(skill.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(3).Select(word => char.ToUpper(word[0])));

    private Texture2D? SkillIcon(SkillDefinition skill)
    {
        var icon = skill.Icon is { Length: > 0 } own ? own : skill.Id; skillIcons ??= [];
        if (skillIcons.TryGetValue(icon, out var ready)) return ready;
        if (SkillIconFile(skill) is not { } path) return null;
        try { using var file = File.OpenRead(path); return skillIcons[icon] = Texture2D.FromStream(device, file); }
        catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException) { return null; }
    }
    private void ClearSkillIcons() { foreach (var icon in skillIcons?.Values ?? Enumerable.Empty<Texture2D>()) icon.Dispose(); skillIcons = null; }

    private static ItemDefinition? HeldItem(ProjectDocument project, string? id) => id is null ? null : project.Items.FirstOrDefault(i => i.Id == id);
    private static string? LacksFor(ProjectDocument project, GameWorldState world, SkillDefinition skill) => SkillRules.Lacks(skill, HeldItem(project, world.EquippedWeaponId), HeldItem(project, world.EquippedOffHandId));

    private void DrawSkillFace(PlayerHud.Box at, SkillDefinition skill, float s, bool pale)
    {
        if (SkillIcon(skill) is { } picture) batch!.Draw(picture, Whole(at), pale ? new XColor(120, 120, 125) : XColor.White);
        else
        {
            // No picture yet: the name, a word to a line, over the button's letter; on a small sign the first letters.
            var ink = pale ? new XColor(150, 144, 130) : new XColor(250, 226, 170); var words = skill.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(3).ToArray();
            if (at.Width < 44 * s || words.Length == 0) { Words(SkillLetters(skill), 14 * s, Middle(at), ink); return; }
            var size = Math.Min(12.5f * s, (float)at.Width / (words.Max(word => word.Length) * .62f)); var top = (float)(at.Y + at.Height * .36) - (words.Length - 1) * size * .55f;
            for (var i = 0; i < words.Length; i++) Words(words[i], size, new XPoint((float)(at.X + at.Width / 2), top + i * size * 1.1f), ink);
        }
    }

    private void DrawSkillBar(PlayerHud.Layout layout, ProjectDocument project, GameWorldState world, ActorState hero)
    {
        var s = (float)layout.Scale; var stamina = world.Stamina ?? HeroRules.MaxStamina(world.SpentPoints); var placing = PlayerWindow == PlayerHud.Skills; var under = PlayerHud.SlotAt(layout, mouse.X, mouse.Y);
        string? told = null; var from = layout.Slots[0];
        Plate(layout.Bar, new(24, 21, 19, 215), new(120, 92, 48), s);
        for (var i = 0; i < layout.Slots.Count; i++)
        {
            var at = layout.Slots[i]; var skill = SkillRules.At(project, world, i);
            var held = aimingSlot == i || leapKey is not null && skill is not null && skill.Id == leapSkill;
            Fill(at, new(12, 11, 11, 235));
            if (skill is not null && !(barDrag == i))
            {
                var wait = hero.Cooldowns.FirstOrDefault(c => c.SkillId == skill.Id)?.Remaining ?? 0; var lacks = LacksFor(project, world, skill); var tired = stamina < (skill.StaminaCost ?? 0); var drained = (skill.ManaCost ?? 0) * (1 - HeroRules.MagicOf(HeroRules.Worn.Of(world, project.Items).Things).Saving) > (world.Mana ?? double.MaxValue);
                DrawSkillFace(at, skill, s, lacks is not null || tired || drained || wait > 0);
                if (wait > 0)
                {
                    var share = Math.Clamp(wait / Math.Max(.1, skill.CooldownMs / 1000), 0, 1); Fill(at with { Height = at.Height * share }, new(0, 0, 0, 165));
                    Words(wait < 1 ? wait.ToString("0.0") : Math.Ceiling(wait).ToString("0"), 21 * s, Middle(at), XColor.White);
                }
                else if (tired) Fill(at with { Y = at.Y + at.Height - 4 * s, Height = 4 * s }, new(66, 140, 58));
                else if (drained) Fill(at with { Y = at.Y + at.Height - 4 * s, Height = 4 * s }, new(44, 98, 190));
                if (under == i) told = skill.Name + (lacks is not null ? $" ({lacks})" : tired ? " (не хватает стамины)" : drained ? " (не хватает маны)" : "");
            }
            var lit = held || placing && under == i && (PickedSkill is not null || barDrag is not null);
            Frame(at, lit ? new(255, 214, 110) : placing ? new(200, 158, 78) : new(104, 82, 48), Math.Max(1, (lit ? 2.5f : 1.5f) * s));
            var key = new PlayerHud.Box(at.X + 2 * s, at.Y + at.Height - 17 * s, 17 * s, 15 * s); Fill(key, new(12, 11, 11, 220)); Words(SkillRules.Keys[i], 12 * s, Middle(key), new(250, 232, 190));
        }
        // What works by itself: smaller, over the bar on the left; bright while it does its work.
        var passives = SkillRules.Of(project, world).Where(SkillRules.IsPassive).ToList();
        for (var i = 0; i < passives.Count; i++)
        {
            var skill = passives[i]; var at = new PlayerHud.Box(layout.Bar.X + i * 40 * s, layout.Swap.Y - 40 * s, 35 * s, 35 * s); var works = SkillRules.Works(skill, world); var useless = LacksFor(project, world, skill) is not null;
            Plate(at, new(24, 21, 19, 215), works && !useless ? new(255, 214, 110) : new(104, 82, 48), works && !useless ? 2 * s : s); DrawSkillFace(at, skill, s, useless || !works && skill.BelowHp is not null);
            if (SkillRules.CountsShots(skill) && !useless) { var count = new PlayerHud.Box(at.X + 14 * s, at.Y + 22 * s, 21 * s, 13 * s); Fill(count, new(12, 11, 11, 220)); Words($"{Math.Min(world.ShotCount ?? 0, skill.EveryShot!.Value - 1)}/{skill.EveryShot}", 10 * s, Middle(count), XColor.White); }
            if (at.Has(mouse.X, mouse.Y)) told = skill.Name + " (действует само)";
        }
        if (barDrag is { } carried && SkillRules.At(project, world, carried) is { } moved) { var ghost = new PlayerHud.Box(mouse.X - from.Width / 2, mouse.Y - from.Height / 2, from.Width, from.Height); Fill(ghost, new(12, 11, 11, 160)); DrawSkillFace(ghost, moved, s, false); }
        if (told is null && placing) told = PickedSkill is null ? "Перетащите умение из окна на слот" : "Нажмите клавишу или слот для умения";
        told ??= QuickTold(layout, project, world);
        if (told is not null) Words(told, 15 * s, new XPoint((float)(layout.Bar.X + layout.Bar.Width / 2), (float)(layout.Swap.Y - (passives.Count > 0 ? 54 : 14) * s)), XColor.White);
    }

    private static SkillDefinition? BashOf(ActorState actor, ProjectDocument project) =>
        actor.CastSkillId is { } id && actor.Action is ("windup" or "recovery") && project.Skills.FirstOrDefault(s => s.Id == id) is { Shape: SkillRules.Bash } skill ? skill : null;
    /// <summary>How far the shield is out: below nothing while it is drawn back, 1 at the blow.</summary>
    private static float Thrust(ActorState actor, SkillDefinition skill)
    {
        if (actor.Action == "windup") { var t = (float)Math.Clamp(actor.ActionTime / Math.Max(.001, skill.WindupMs / 1000), 0, 1); return t < .7f ? -.38f * MathF.Sin(t / .7f * MathF.PI / 2) : -.38f + 1.38f * (t - .7f) / .3f; }
        var back = (float)Math.Clamp(actor.ActionTime / GameWorld.BashRecoverySeconds, 0, 1); return 1 - back * back;
    }
    /// <summary>The blow of a shield: a wave of dust before it.</summary>
    private void DrawBash(EffectState effect, SkillDefinition skill)
    {
        var way = new XPoint((float)effect.DirX, (float)effect.DirZ); var at = new XPoint((float)effect.X, (float)effect.Z); var t = (float)Math.Clamp(effect.Time / .3, 0, 1); if (t >= 1) return;
        var start = at - way * .8f; var turn = MathF.Atan2(way.Y, way.X); var half = MathF.PI / 180 * (float)(skill.ArcDegrees ?? 110) * .45f;
        for (var ring = 0; ring < 3; ring++)
        {
            var far = .7f + (float)skill.Range * (.25f + .95f * t) - ring * .17f; XPoint? last = null;
            for (var i = 0; i <= 14; i++)
            {
                var a = turn - half + 2 * half * i / 14; var here = start + new XPoint(MathF.Cos(a), MathF.Sin(a)) * far + new XPoint(0, -.35f);
                if (last is { } before) DrawLine(before, here, (.11f - ring * .03f) * (1 - t * .5f), Faint(new XColor(245, 238, 222), (1 - t) * (.75f - ring * .2f) * MathF.Sin(i / 14f * MathF.PI)));
                last = here;
            }
        }
        DrawFx("hit_flash", effect.Time, at + new XPoint(0, -HandHeight), turn, .7f, .03); DrawFx("step_dust", effect.Time, at + way * .3f, 0, 1.3f);
    }

    /// <summary>The mouse is over the map while something is carried from a window: its place under the cursor lights up.</summary>
    public void Hover(System.Windows.Point screen) { var at = PointFromScreen(screen); var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this); mouse = new((float)(at.X * dpi.DpiScaleX), (float)(at.Y * dpi.DpiScaleY)); }
    /// <summary>The place of the bar under a point of the screen, for a skill dropped from its window.</summary>
    public int? SlotUnder(System.Windows.Point screen)
    {
        if (!IsVisible) return null;
        var at = PointFromScreen(screen); var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        return PlayerHud.SlotAt(PlayerHud.For(ActualWidth * dpi.DpiScaleX, ActualHeight * dpi.DpiScaleY), at.X * dpi.DpiScaleX, at.Y * dpi.DpiScaleY);
    }
}
