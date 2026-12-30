namespace TheEnd.Runtime.Library;

/// <summary>
/// Those who sit in a tavern: a mug or a piece of bread goes from the table to the mouth and back, each guest at a pace of their own.
/// They sit by the clip «sit»; only the hands and what they hold are led here. Units and axes as in <see cref="FieldMotion"/>.
/// </summary>
public static class TavernMotion
{
    public const string Drinks = "tavern_drink", Eats = "tavern_eat";
    public static bool Is(string? gesture) => gesture is Drinks or Eats;
    /// <summary>Where the hand is, how far what it holds is tipped, and whether it is at the mouth now.</summary>
    public readonly record struct Pose(double X, double Y, double Turn, bool AtMouth);

    /// <summary>One guest drinks more often than another and not in step with them: the seed is any number that belongs to the guest.</summary>
    public static Pose At(string gesture, double seconds, int seed)
    {
        double own = Math.Abs(seed % 97) / 97.0, drink = gesture == Drinks ? 1 : 0, whole = drink == 1 ? 7 + own * 5 : 4 + own * 2.5; var at = (seconds + own * 31) % whole;
        // Up, there for a while, down; the rest of the time it stands on the table.
        double up = .7, stays = drink == 1 ? 1.5 : .9, share = at < up ? at / up : at < up + stays ? 1 : at < up * 2 + stays ? 1 - (at - up - stays) / up : 0; share = share * share * (3 - 2 * share);
        var mouth = at >= up && at < up + stays; var gulp = mouth ? Math.Sin((at - up) * 9) * 1.2 : 0;
        return drink == 1 ? new(44 - 14 * share, -34 - 34 * share + gulp, -.68 * share, mouth) : new(42 - 15 * share, -30 - 32 * share + gulp, -.25 * share, mouth);
    }
}
