namespace TheEnd.Runtime.Library;

/// <summary>What stands in the sky and how shadows lie. Along: metres of shadow to the right for a metre of height (to the left when negative); Strength 0..1.</summary>
public readonly record struct SkyLight(string Name, double Along, double Strength);

/// <summary>
/// The two suns and the moon, from the book of the creation of the world: Solarius rises in the east and sets in the west, Luminor goes the other way,
/// they shine in turn and rest when the night comes, and at night there is Argentia. The day is twenty parts of thirty two, the night twelve: here from
/// six to nine in the evening and from nine to six. East is to the right. The second sun rises where the first has set, so a shadow swings there and back in a day without a jump.
/// </summary>
public static class Suns
{
    public const double Dawn = 6, HandOver = 13.5, Sunset = 21;
    /// <summary>The longest shadow and how far up the screen it lies, metres for a metre of height.</summary>
    public const double Longest = .95, Aback = .3;
    public const double DayStrength = .34, NightStrength = .17;

    public static SkyLight At(double hour, double rain = 0)
    {
        hour = (hour % 24 + 24) % 24; var night = hour is < Dawn or >= Sunset; var clear = 1 - .8 * Math.Clamp(rain, 0, 1);
        var since = night ? (hour < Dawn ? hour + 24 : hour) - Sunset : hour < HandOver ? hour - Dawn : hour - HandOver; var lasts = night ? 24 - Sunset + Dawn : HandOver - Dawn;
        // From one edge of the sky to the other: -1 where the shadow lies to the left, 1 to the right.
        var way = -Math.Cos(Math.PI * since / lasts); if (!night && hour >= HandOver) way = -way;
        // At dawn and dusk one light goes out before the other has any strength.
        var edge = Math.Min(Math.Abs(hour - Dawn), Math.Abs(hour - Sunset)); var fade = LedgeField.Smooth(0, 1, edge);
        return new(night ? "Аргентия" : hour < HandOver ? "Солариус" : "Люминор", way * Longest, (night ? NightStrength : DayStrength) * fade * clear);
    }
}
