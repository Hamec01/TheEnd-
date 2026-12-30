namespace TheEnd.Runtime.Library;

/// <summary>
/// Where a chibi's hands are when it is not striking. The rig has no hand bones, so they hang from the chest as at the ends of its sleeves and
/// follow its breathing and swaying; walking swings them, one forward as the other goes back. Composer units, feet at the origin, y down,
/// the figure looking right: the main hand is on the right, the other on the left.
/// </summary>
public static class RigHands
{
    /// <summary>A hand, the shoulder its wrist looks to, how a thing held in it leans outwards (radians), and the figure's size against a grown one.</summary>
    public readonly record struct Place(double X, double Y, double ShoulderX, double ShoulderY, double Lean, double Scale);

    /// <summary>From the chest bone: the ends of the sleeves and the shoulders.</summary>
    private const double Out = 62, Down = 12, ShoulderOut = 46, ShoulderUp = 34;
    /// <summary>How far a swinging hand goes, and how much less it does with a thing in it.</summary>
    private const double Stride = 7, RunStride = 12, Loaded = .45;
    /// <summary>A long weapon leans away from the face; a bow is held higher, by its middle, so its lower end clears the ground.</summary>
    public const double WeaponLean = .3, BowLean = .32, BowUp = 24;

    public static Place At(RigClip clip, int frame, bool main, bool holds = false, bool bow = false, double girth = 1, double stature = 1)
    {
        var place = Ordinary(clip, frame, main, holds, bow, girth);
        return stature == 1 ? place : new(place.X * stature, place.Y * stature, place.ShoulderX * stature, place.ShoulderY * stature, place.Lean, place.Scale * stature);
    }
    private static Place Ordinary(RigClip clip, int frame, bool main, bool holds, bool bow, double girth)
    {
        var m = clip.Frames[frame]["chest"]; var side = main ? 1 : -1;
        (double X, double Y) Of(double x, double y) => (m[0] * x + m[2] * y + m[4], m[1] * x + m[3] * y + m[5]);
        var scale = Math.Sqrt(m[0] * m[0] + m[1] * m[1]);
        // Composer authors the seated palms; their matrices already include age, lean and breathing.
        var palmBone = main ? "token_palm_main" : "token_palm_off";
        if (clip.Name is "sit" or "rest" or "council_talk" or "eat_at_hearth" or "tell_stories"
            && clip.Frames[frame].TryGetValue(palmBone, out var palm))
        {
            var (shoulderX, shoulderY) = Of(side * ShoulderOut, -ShoulderUp);
            return new(palm[4], palm[5], shoulderX, shoulderY, Math.Atan2(m[1], m[0]), scale);
        }
        var stride = clip.Name switch { "walk" => Stride, "run" => RunStride, _ => 0 } * (holds ? Loaded : 1);
        var swing = Math.Sin(2 * Math.PI * frame / clip.Frames.Count) * side;
        var (x, y) = Of(side * Out * girth + swing * stride, Down - Math.Abs(swing) * stride * .3 - (bow ? BowUp : 0));
        var (sx, sy) = Of(side * ShoulderOut * girth, -ShoulderUp);
        return new(x, y, sx, sy, side * (bow ? BowLean : WeaponLean) + swing * stride * .012, scale);
    }
}
