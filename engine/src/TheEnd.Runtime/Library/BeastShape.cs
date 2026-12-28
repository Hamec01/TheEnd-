namespace TheEnd.Runtime.Library;

/// <summary>
/// Where the body is in every frame of an animal's painted sheet, found from the picture itself. A place on the body is given by shares, so a
/// wound stays on the same side of the animal while it runs, crouches and falls.
/// </summary>
public sealed class BeastShape
{
    private const int Steps = 40;
    private readonly record struct Frame(double Left, double Width, double[] Back, double[] Deep, double[] Across);
    private readonly Frame[] frames;
    private BeastShape(Frame[] frames) => this.frames = frames;

    /// <summary>Opaque tells whether a pixel of the sheet is fur; the frames lie in a row.</summary>
    public static BeastShape Read(Func<int, int, bool> opaque, int width, int height, int count)
    {
        // Single specks beside the animal are not its body.
        const int Solid = 8;
        var frames = new Frame[count];
        for (var f = 0; f < count; f++)
        {
            var back = new int[width]; var deep = new int[width]; int left = -1, right = -1;
            for (var x = 0; x < width; x++)
            {
                for (int y = 0, run = 0; y <= height; y++)
                {
                    if (y < height && opaque(f * width + x, y)) { run++; continue; }
                    if (run >= Solid) { back[x] = y - run; deep[x] = run; break; }
                    run = 0;
                }
                if (deep[x] == 0) continue;
                if (left < 0) left = x; right = x;
            }
            if (left < 0) { frames[f] = new(0, 0, new double[Steps + 1], new double[Steps + 1], new double[Steps + 1]); continue; }
            double wide = right - left + 1; var near = Math.Max(1, (int)(wide * .03)); var backs = new double[Steps + 1]; var deeps = new double[Steps + 1]; var across = new double[Steps + 1];
            // An arrow stands in flesh, not in an ear or between the antlers: from here on only the thick of the body counts.
            Flesh(opaque, f * width, width, height, back, deep); int first = Array.FindIndex(deep, d => d > 0), last = Array.FindLastIndex(deep, d => d > 0);
            for (var i = 0; i <= Steps; i++)
            {
                // A tuft of fur must not throw a mark up and down: the line of the back is taken from the columns around.
                var at = Math.Clamp(left + (int)((wide - 1) * i / Steps), first, last); while (deep[at] == 0) at--; across[i] = at; var around = Enumerable.Range(at - near, near * 2 + 1).Where(x => x >= left && x <= right && deep[x] > 0).ToList();
                backs[i] = around.Average(x => back[x]); deeps[i] = around.Min(x => back[x] + deep[x]) - backs[i];
            }
            frames[f] = new(left, wide, backs, deeps, across);
        }
        return new(frames);
    }

    /// <summary>The top and the depth of the thick of the body in every column: what is much thinner than the trunk, as ears, antlers, legs and a tail are, is left out.</summary>
    private static void Flesh(Func<int, int, bool> opaque, int from, int width, int height, int[] back, int[] deep)
    {
        var cell = Math.Max(1, width / 128); int w = width / cell, h = height / cell; var inside = new float[w * h];
        for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) inside[y * w + x] = opaque(from + x * cell + cell / 2, y * cell + cell / 2) ? 1e6f : 0;
        Spread(inside, w, h, true); var trunk = inside.Max(); if (trunk <= 0) return;
        var core = trunk * ThickShare; var off = new float[w * h]; for (var i = 0; i < off.Length; i++) off[i] = inside[i] >= core ? 0 : 1e6f;
        Spread(off, w, h, false); Array.Clear(back); Array.Clear(deep);
        for (var x = 0; x < w; x++)
        {
            // The deepest piece of the column: over the back of a hare that sits there are its ears.
            int top = 0, end = 0; for (int y = 0, run = 0; y <= h; y++) { if (y < h && inside[y * w + x] > 0 && off[y * w + x] < core) { run++; continue; } if (run > end - top) (top, end) = (y - run, y); run = 0; }
            if (end == top) continue;
            for (var c = 0; c < cell; c++) (back[x * cell + c], deep[x * cell + c]) = (top * cell, (end - top) * cell);
        }
    }
    private const float ThickShare = .52f;
    /// <summary>How far every cell is from the nearest nought, in cells.</summary>
    private static void Spread(float[] far, int w, int h, bool edge)
    {
        float Of(int x, int y) => x < 0 || y < 0 || x >= w || y >= h ? edge ? 0 : 1e6f : far[y * w + x];
        for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) if (far[y * w + x] > 0) far[y * w + x] = Math.Min(far[y * w + x], Math.Min(Math.Min(Of(x - 1, y), Of(x, y - 1)) + 1, Math.Min(Of(x - 1, y - 1), Of(x + 1, y - 1)) + 1.414f));
        for (var y = h - 1; y >= 0; y--) for (var x = w - 1; x >= 0; x--) if (far[y * w + x] > 0) far[y * w + x] = Math.Min(far[y * w + x], Math.Min(Math.Min(Of(x + 1, y), Of(x, y + 1)) + 1, Math.Min(Of(x + 1, y + 1), Of(x - 1, y + 1)) + 1.414f));
    }

    /// <summary>Length of the body in this frame, in pixels of the sheet.</summary>
    public double Length(int frame) => frames[frame].Width;
    /// <summary>The column in the middle of the body in this frame.</summary>
    public double Middle(int frame) => frames[frame].Left + (frames[frame].Width - 1) / 2;
    /// <summary>
    /// How the bones are laid where the body lay: as long as it was, a heap a little shorter, with their middle under its middle. The body and the
    /// bones are given in pixels of their own pictures. Gives metres to a pixel of the bones, and how far their middle is from the feet's place.
    /// </summary>
    public static (double PerPixel, double Aside) LayBones(double bodyLength, double bodyMiddle, double bodyPivot, double bodyPerPixel, bool left, double bonesLength, bool heap) =>
        (bodyLength * bodyPerPixel * (heap ? HeapShare : BonesShare) / Math.Max(1, bonesLength), (bodyMiddle - bodyPivot) * bodyPerPixel * (left ? -1 : 1));
    public const double BonesShare = .95, HeapShare = .75;
    /// <summary>The pixel of the frame at a share of the way from the tail to the nose, and from the back down into the side. The belly is never reached: legs are below it.</summary>
    public (double X, double Y) At(int frame, double along, double down)
    {
        var f = frames[frame]; var step = Math.Clamp(along, 0, 1) * Steps; var i = Math.Min(Steps - 1, (int)step); var part = step - i;
        double Between(double[] line) => line[i] + (line[i + 1] - line[i]) * part;
        return (Between(f.Across), Between(f.Back) + Math.Clamp(Between(f.Deep), 0, f.Width * .3) * down);
    }

    /// <summary>A mark is placed for a person seen from the front; on an animal the chest is its side, and the face its head.</summary>
    public static (double Along, double Down) PlaceOf(bool head, double u, double v) =>
        head ? (Math.Clamp(.8 + (u - .5) * .4, .74, .88), .5) : (.44 + (u - .5) * .6, Math.Clamp(.3 + (v - .45) * 1.1, .3, .66));
}
