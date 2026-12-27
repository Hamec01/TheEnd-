namespace TheEnd.Runtime.Library;

/// <summary>
/// Where the body is in every frame of an animal's painted sheet, found from the picture itself. A place on the body is given by shares, so a
/// wound stays on the same side of the animal while it runs, crouches and falls.
/// </summary>
public sealed class BeastShape
{
    private const int Steps = 40;
    private readonly record struct Frame(double Left, double Width, double[] Back, double[] Deep);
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
            if (left < 0) { frames[f] = new(0, 0, new double[Steps + 1], new double[Steps + 1]); continue; }
            double wide = right - left + 1; var near = Math.Max(1, (int)(wide * .03)); var backs = new double[Steps + 1]; var deeps = new double[Steps + 1];
            for (var i = 0; i <= Steps; i++)
            {
                // A tuft of fur must not throw a mark up and down: the line of the back is taken from the columns around.
                var at = left + (int)((wide - 1) * i / Steps); var around = Enumerable.Range(at - near, near * 2 + 1).Where(x => x >= left && x <= right && deep[x] > 0).ToList(); if (around.Count == 0) continue;
                backs[i] = around.Average(x => back[x]); deeps[i] = around.Min(x => back[x] + deep[x]) - backs[i];
            }
            frames[f] = new(left, wide, backs, deeps);
        }
        return new(frames);
    }

    /// <summary>Length of the body in this frame, in pixels of the sheet.</summary>
    public double Length(int frame) => frames[frame].Width;
    /// <summary>The pixel of the frame at a share of the way from the tail to the nose, and from the back down into the side. The belly is never reached: legs are below it.</summary>
    public (double X, double Y) At(int frame, double along, double down)
    {
        var f = frames[frame]; var step = Math.Clamp(along, 0, 1) * Steps; var i = Math.Min(Steps - 1, (int)step); var part = step - i;
        double Between(double[] line) => line[i] + (line[i + 1] - line[i]) * part;
        return (f.Left + (f.Width - 1) * Math.Clamp(along, 0, 1), Between(f.Back) + Math.Clamp(Between(f.Deep), 0, f.Width * .3) * down);
    }

    /// <summary>A mark is placed for a person seen from the front; on an animal the chest is its side, and the face its head.</summary>
    public static (double Along, double Down) PlaceOf(bool head, double u, double v) =>
        head ? (Math.Clamp(.8 + (u - .5) * .4, .74, .88), .5) : (.48 + (u - .5) * .8, Math.Clamp(.3 + (v - .45) * 1.1, .3, .66));
}
