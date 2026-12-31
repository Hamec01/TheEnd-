using System.Collections.Concurrent;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>The shelf of parts at the smithy, of swords, helmets, armour and shields: one kind at a time, in pictures and by pages. Which of them are open to the hero is said by <see cref="GameWorld.Closed"/>.</summary>
public sealed partial class NativeViewport
{
    /// <summary>A cell of the shelf, the size of the picture against the artist's, and the point of the picture that stands at (half the width, JointAt) of the cell.</summary>
    private readonly record struct Shelf(double Wide, double Tall, double Scale, int JointX, int JointY, double JointAt)
    {
        public int Columns => (int)(ShelfWide / Wide);
    }
    private const double ShelfTop = SwordRow + 196, ShelfWide = 700, ShelfFoot = 44, ShelfEdge = 10;
    private static Shelf ShelfOf(string kind) => kind switch { "guard" => new(140, 104, .28, 240, 160, 46), "hilt" => new(70, 142, .37, 120, 40, 8), "helm" => new(116, 118, .105, 610, 650, 58), "cuirass" => new(116, 106, .1, 560, 720, 52), "pauldrons" => new(116, 78, .1, 566, 583, 36), "belt" => new(116, 78, .1, 580, 1020, 36), "shield" => new(100, 134, .105, 440, 600, 66), "boss" => new(77, 84, .17, 440, 600, 40), _ => new(70, 172, .155, 160, 1100, 164) };
    private static IReadOnlyList<SmithSwords.Part> PartsOnShelf(string kind) => SmithSwords.All(kind) is { Count: > 0 } ofSword ? ofSword : SmithArmour.All(kind);
    /// <summary>What the thing in work is put together of: the kind of part, its word, and which is picked.</summary>
    private static IReadOnlyList<(string Kind, string Name, SmithSwords.Part Part)> KindsIn(ForgeState f)
    {
        if (SmithArmour.Find(f.Parts) is { } work) return [.. SmithArmour.Kinds(work.Thing).Select((k, i) => (k.Kind, k.Name, (SmithSwords.Part)work.Pieces[i]))];
        var (blade, guard, hilt) = SmithSwords.Of(f.Parts); return [("blade", "Клинок", blade), ("guard", "Гарда", guard), ("hilt", "Рукоять", hilt)];
    }
    private static SmithSwords.Part PickedPart(ForgeState f, string kind) => KindsIn(f).FirstOrDefault(k => k.Kind == kind).Part ?? PartsOnShelf(kind)[0];
    /// <summary>The open shelf, null when none, and its page.</summary>
    private string? shelfKind; private int shelfPage;
    /// <summary>The closed part that was clicked: its lesson stays in the foot of the shelf with the button to pay for it.</summary>
    private string? askedPart;
    private static PlayerHud.Box LearnButton(PlayerHud.Box plate) => new(plate.X + plate.Width - 296, plate.Y + plate.Height - 39, 136, 30);
    private static SmithLessons.Lesson? LessonOf(GameWorldState world, ForgeState f, string kind, SmithSwords.Part part) => GameWorld.Closed(f, part, world.LearnedParts) ? SmithLessons.Find(f.SmithId, kind, part.Id) : null;
    private static bool MayLearn(GameWorldState world, SmithLessons.Lesson lesson) => (world.ForgeTrust ?? 0) >= lesson.Trust && world.Gold >= lesson.Price;
    private static int ShelfRows(string kind, Shelf shelf, int height) => Math.Min((PartsOnShelf(kind).Count + shelf.Columns - 1) / shelf.Columns, Math.Clamp((int)((height - ShelfTop - ShelfFoot - 2 * ShelfEdge - 6) / shelf.Tall), 1, shelf.Wide > 100 ? 3 : 2));
    private static int ShelfHolds(string kind, int height) => ShelfOf(kind) is var shelf ? shelf.Columns * ShelfRows(kind, shelf, height) : 1;
    private static int ShelfPages(string kind, int height) => (PartsOnShelf(kind).Count + ShelfHolds(kind, height) - 1) / ShelfHolds(kind, height);
    private static PlayerHud.Box ShelfPlate(string kind, int width, int height) => ShelfOf(kind) is var shelf ? new(width / 2.0 - ShelfWide / 2 - ShelfEdge, ShelfTop, ShelfWide + 2 * ShelfEdge, ShelfRows(kind, shelf, height) * shelf.Tall + ShelfFoot + 2 * ShelfEdge) : default;
    private static PlayerHud.Box ShelfTurn(PlayerHud.Box plate, bool next) => new(plate.X + plate.Width - (next ? 44 : 150), plate.Y + plate.Height - 38, 34, 28);

    /// <summary>The button of a kind opens its shelf at the part that is picked, and closes it.</summary>
    private void OpenShelf(string kind, ForgeState f, int height)
    {
        askedPart = null;
        if (shelfKind == kind) { shelfKind = null; return; }
        shelfKind = kind; shelfPage = PartsOnShelf(kind).ToList().IndexOf(PickedPart(f, kind)) / ShelfHolds(kind, height);
    }
    private static IEnumerable<(SmithSwords.Part Part, PlayerHud.Box At)> OnShelf(string kind, int page, int width, int height)
    {
        var shelf = ShelfOf(kind); var plate = ShelfPlate(kind, width, height); var holds = ShelfHolds(kind, height); var all = PartsOnShelf(kind);
        for (var i = 0; i < holds && page * holds + i < all.Count; i++) yield return (all[page * holds + i], new(plate.X + ShelfEdge + i % shelf.Columns * shelf.Wide, plate.Y + ShelfEdge + i / shelf.Columns * shelf.Tall, shelf.Wide, shelf.Tall));
    }
    /// <summary>A click on the shelf stays on it: a part is picked, a page turned. False when the click is beside it.</summary>
    private bool ShelfClick(GameWorldState world, double x, double y, int width, int height, bool left, Action<PlayerInput> send)
    {
        if (shelfKind is not { } kind || world.Forge is not { } f || !Forging.Over(f)) return false; var plate = ShelfPlate(kind, width, height); if (!plate.Has(x, y)) return false; if (!left) return true;
        shelfPage = Math.Min(shelfPage, ShelfPages(kind, height) - 1);
        if (askedPart is { } asked && LearnButton(plate).Has(x, y) && PartsOnShelf(kind).FirstOrDefault(p => p.Id == asked) is { } wanted && LessonOf(world, f, kind, wanted) is { } lesson && MayLearn(world, lesson)) { askedPart = null; send(new() { Type = "forgeDo", ChoiceId = $"learn-{kind}-{asked}" }); return true; }
        askedPart = null; if (ShelfTurn(plate, false).Has(x, y)) shelfPage = Math.Max(0, shelfPage - 1); else if (ShelfTurn(plate, true).Has(x, y)) shelfPage = Math.Min(ShelfPages(kind, height) - 1, shelfPage + 1);
        else foreach (var (part, at) in OnShelf(kind, shelfPage, width, height)) if (at.Has(x, y)) if (LessonOf(world, f, kind, part) is not null) askedPart = part.Id; else send(new() { Type = "forgeDo", ChoiceId = $"part-{kind}-{part.Id}" });
        return true;
    }
    private void DrawShelf(ForgeState f, GameWorldState world, int width, int height)
    {
        TakePartPictures(); if (shelfKind is not null && KindsIn(f).All(k => k.Kind != shelfKind)) shelfKind = null; if (shelfKind is not { } kind) return;
        var shelf = ShelfOf(kind); var plate = ShelfPlate(kind, width, height); var pages = ShelfPages(kind, height); shelfPage = Math.Min(shelfPage, pages - 1); var worn = PickedPart(f, kind); var told = PartsOnShelf(kind).FirstOrDefault(p => p.Id == askedPart) ?? worn; var hovers = false;
        Plate(plate, new(24, 21, 19, 250), new(120, 92, 48), 1);
        foreach (var (part, at) in OnShelf(kind, shelfPage, width, height))
        {
            var closed = GameWorld.Closed(f, part, world.LearnedParts); var lesson = LessonOf(world, f, kind, part); var over = at.Has(mouse.X, mouse.Y); if (over) { told = part; hovers = part.Id != askedPart; } var box = new PlayerHud.Box(at.X + 2, at.Y + 2, at.Width - 4, at.Height - 4);
            Plate(box, part == worn ? new(70, 54, 28) : over ? new(56, 49, 42) : new(38, 34, 31), part == worn || part.Id == askedPart ? new(255, 214, 110) : over ? new(228, 180, 84) : new(62, 54, 45), 1);
            if (part.Id == SmithArmour.None) Words("нет", 15, Middle(box), new(190, 180, 165)); else if (PartPicture($"{kind}_{part.Id}", shelf.Scale) is { } picture) batch!.Draw(picture, new XPoint(MathF.Round((float)(at.X + at.Width / 2 - shelf.JointX * shelf.Scale)), MathF.Round((float)(at.Y + shelf.JointAt - shelf.JointY * shelf.Scale))), closed ? new XColor(112, 104, 100) : XColor.White);
            if (closed) Words(lesson is null ? "закрыто" : MayLearn(world, lesson) ? "научит" : "учит", 12, new((float)(at.X + at.Width / 2), (float)(at.Y + at.Height - 14)), lesson is null ? new(150, 136, 120) : MayLearn(world, lesson) ? new(150, 220, 130) : new(255, 200, 110));
        }
        float line = (float)(plate.Y + plate.Height - 24), from = (float)plate.X + 16;
        if (!hovers && askedPart is not null && LessonOf(world, f, kind, told) is { } ready && MayLearn(world, ready)) { var pay = LearnButton(plate); var lit = pay.Has(mouse.X, mouse.Y); Plate(pay, lit ? new(92, 68, 30) : new(56, 46, 30), new(228, 180, 84), 1); Words($"Научиться · {ready.Price}", 14, Middle(pay), XColor.White); }
        Words(PartWords(f, world, kind, told), 15, new(from, line), GameWorld.Closed(f, told, world.LearnedParts) ? new(255, 180, 120) : XColor.White, true);
        if (pages < 2) return;
        foreach (var next in (ReadOnlySpan<bool>)[false, true]) { var turn = ShelfTurn(plate, next); var may = next ? shelfPage < pages - 1 : shelfPage > 0; var lit = may && turn.Has(mouse.X, mouse.Y); Plate(turn, lit ? new(92, 68, 30) : new(38, 34, 31), may ? new(150, 118, 62) : new(62, 54, 45), 1); Words(next ? "▸" : "◂", 17, Middle(turn), may ? XColor.White : new(110, 100, 90)); }
        Words($"{shelfPage + 1} из {pages}", 14, new((float)(plate.X + plate.Width - 80), line), new(190, 180, 165));
    }
    private static string PartWords(ForgeState f, GameWorldState world, string kind, SmithSwords.Part part)
    {
        var name = char.ToUpper(part.Name[0]) + part.Name[1..]; if (LessonOf(world, f, kind, part) is { } lesson) return (world.ForgeTrust ?? 0) < lesson.Trust ? $"{name} · урок {lesson.Price} зол. · доверие {world.ForgeTrust ?? 0} из {lesson.Trust}" : world.Gold < lesson.Price ? $"{name} · урок {lesson.Price} зол., у вас {world.Gold}" : $"{name} · кузнец научит за {lesson.Price} зол.";
        if (GameWorld.Closed(f, part, world.LearnedParts)) return name + " · здесь этому не учат, спросите другого кузнеца";
        if (part is SmithArmour.Piece piece)
        {
            if (SmithArmour.Find(SmithArmour.With(f.Parts!, kind, part.Id)) is not { } work) return name; List<string> takes = []; if (piece.Ingots > 0) takes.Add($"слитков {piece.Ingots}"); if (piece.Stuff is { } stuff) takes.Add($"{SmithGoods.Word(stuff)} {piece.StuffCount}");
            var gives = work.Thing == SmithArmour.Shield && kind == "shield" ? $" · блок {SmithArmour.BlockOf(work, 2) * 100:0}%" : work.Thing == SmithArmour.Body && kind == "cuirass" ? piece.Weight switch { "light" => " · лёгкий", "heavy" => " · тяжёлый", _ => " · средний" } : "";
            return name + (piece.Armour > 0 ? $" · броня +{piece.Armour:0.#}" : "") + gives + (takes.Count > 0 ? $" · {string.Join(", ", takes)}" : "");
        }
        if (part is SmithSwords.Blade blade && SmithGoods.Find(SmithGoods.SwordOf(50, SmithSwords.With(f.Parts, kind, part.Id)))?.Attacks?[0] is { } blow)
            return $"{name}, {blade.Cm} см · достаёт {blow.Reach:0.0} м · удар {(blow.WindupMs + blow.ActiveMs + blow.RecoveryMs) / 1000:0.00} с · урон {(Math.Abs(blade.Harm - 1) < .005 ? "обычный" : $"{(blade.Harm > 1 ? "+" : "−")}{Math.Abs(blade.Harm - 1) * 100:0}%")}{(blade.TwoHanded ? " · две руки" : "")}";
        return part is SmithSwords.Hilt hilt ? $"{name} · из чего: {SmithGoods.Word(SmithSwords.StuffOf(hilt))}" : name;
    }

    // ---------- The pictures of the shelf: read small on a worker, a few taken by the graphics card each frame ----------
    private readonly Dictionary<string, Texture2D?> partPictures = new(StringComparer.Ordinal); private readonly ConcurrentQueue<(string Name, int Width, int Height, byte[] Pixels)> partsRead = new();
    /// <summary>One reader at a time: a page of the artist's pictures must not take every core of a weak machine.</summary>
    private readonly SemaphoreSlim partReading = new(1, 1);
    private Texture2D? PartPicture(string name, double scale)
    {
        if (partPictures.TryGetValue(name, out var known)) return known; partPictures[name] = null; _ = ReadPart(name, scale); return null;
    }
    private async Task ReadPart(string name, double scale)
    {
        await partReading.WaitAsync();
        try
        {
            await Task.Run(() =>
            {
                using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "asset-packs", "smith-v1", name + ".png")); var whole = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                var small = new FormatConvertedBitmap(new TransformedBitmap(new FormatConvertedBitmap(whole, PixelFormats.Pbgra32, null, 0), new ScaleTransform(scale, scale)), PixelFormats.Bgra32, null, 0);
                int w = small.PixelWidth, h = small.PixelHeight; var pixels = new byte[w * h * 4]; small.CopyPixels(pixels, w * 4, 0); for (var i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
                partsRead.Enqueue((name, w, h, pixels));
            });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException) { }
        finally { partReading.Release(); }
    }
    private void TakePartPictures()
    {
        for (var n = 0; n < 4 && partsRead.TryDequeue(out var read); n++) { if (partPictures.TryGetValue(read.Name, out var old)) old?.Dispose(); var picture = new Texture2D(device, read.Width, read.Height); picture.SetData(read.Pixels); partPictures[read.Name] = picture; }
    }
    private void ClearShelf() { foreach (var picture in partPictures.Values) picture?.Dispose(); partPictures.Clear(); partsRead.Clear(); shelfKind = null; }
}
