using System.IO;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>What drifts over the land in the game: the mist of <see cref="MistField"/> and the smoke of the volcanoes.</summary>
public sealed partial class NativeViewport
{
    private Texture2D? mistSheet, smokeSheet; private bool airAsked;
    private ProjectDocument? smokeOf; private readonly Dictionary<string, (double X, double Y, double Width)[]> smokes = new(StringComparer.Ordinal);
    private List<MistBank> mistBanks = [];

    private void PrepareAir()
    {
        if (airAsked) return; airAsked = true;
        Texture2D? Sheet(string name)
        {
            try { using var file = File.OpenRead(Path.Combine(VolcanoKit.Bundled, name)); return Texture2D.FromStream(device, file); }
            catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException) { return null; } // without the picture the air is clear
        }
        mistSheet = Sheet("silence_mist.png"); smokeSheet = Sheet("volcano_smoke.png");
    }

    /// <summary>The banks behind the hero before the people, those in front after them and thinner: the hero is never lost in it.</summary>
    private void DrawMist(double left, double top, double right, double bottom, double heroZ, bool front)
    {
        if (mist is not { Empty: false } field) return; PrepareAir(); if (mistSheet is not { } sheet) return;
        if (!front) mistBanks = field.Banks(left, top, right, bottom, (DateTime.UtcNow - playStarted).TotalSeconds);
        int w = sheet.Width / 4, h = sheet.Height / 2;
        foreach (var bank in mistBanks)
        {
            if (bank.Z > heroZ != front) continue; var now = (int)bank.Frame % MistField.Frames; var on = (float)(bank.Frame - Math.Floor(bank.Frame)); var alpha = (float)bank.Alpha * (front ? .6f : 1);
            void One(int frame, float part) => batch!.Draw(sheet, new XPoint((float)bank.X, (float)bank.Z), new XRectangle(frame % 4 * w, frame / 4 * h, w, h), new XColor(255, 255, 255, (int)(255 * Math.Clamp(alpha * part, 0, 1))), 0, new XPoint(w / 2f, h * .9f), new XPoint((float)(bank.Width / w)), bank.Flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
            One(now, 1 - on); One((now + 1) % MistField.Frames, on);
        }
    }

    /// <summary>The smoke over the craters of a placed volcano, drawn right after it.</summary>
    private void DrawSmoke(DrawSprite sprite, ProjectDocument project)
    {
        if (!ReferenceEquals(smokeOf, project))
        {
            smokeOf = project; smokes.Clear();
            foreach (var p in project.Placements) if (p.PrefabId is { } prefab && prefab.StartsWith("prefab-lib-", StringComparison.Ordinal) && VolcanoKit.Craters(prefab["prefab-lib-".Length..]) is { Length: > 0 } craters) smokes[p.Id] = craters;
        }
        if (smokes.Count == 0 || !smokes.TryGetValue(sprite.Id, out var here)) return; PrepareAir(); if (smokeSheet is not { } sheet) return;
        int w = sheet.Width / 6, h = sheet.Height / 2; var time = (DateTime.UtcNow - playStarted).TotalSeconds;
        for (var n = 0; n < here.Length; n++)
        {
            var (x, y, wide) = here[n]; if (sprite.FlipX == true) x = 1 - x; var at = time * VolcanoKit.Fps * .5 + n * 5; var now = (int)Math.Floor(at) % VolcanoKit.Frames; var on = (float)(at - Math.Floor(at)); // a column that tall moves slowly
            void One(int frame, float part) => batch!.Draw(sheet, new XPoint((float)(sprite.X + (x - .5) * sprite.Width), (float)(sprite.Z + (y - .5) * sprite.Height)), new XRectangle(frame % 6 * w, frame / 6 * h, w, h), new XColor(255, 255, 255, (int)(225 * part)), 0, new XPoint(w / 2f, h * .97f), new XPoint((float)(wide * sprite.Width * 1.3 / w)), SpriteEffects.None, 0);
            One(now, 1 - on); One((now + 1) % VolcanoKit.Frames, on);
        }
    }
    private void ClearAir() { mistSheet?.Dispose(); smokeSheet?.Dispose(); mistSheet = smokeSheet = null; airAsked = false; }
}
