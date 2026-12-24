namespace TheEnd.Runtime.Library;

/// <summary>Animals drawn as whole painted sheets instead of the chibi put together of parts. A character is one when its look says so: "beast:wolf_grey".</summary>
public static class Beasts
{
    public const string Prefix = "beast:", Pack = "chibi-wolves-v1";
    public static readonly IReadOnlyList<(string MotionSet, string Name)> All = [("beast:wolf_grey", "Серый волк"), ("beast:wolf_black", "Чёрный волк"), ("beast:wolf_white", "Белый волк")];
    /// <summary>"wolf_grey" of "beast:wolf_grey"; null for people.</summary>
    public static string? BeastOf(string? motionSet) => motionSet is not null && motionSet.StartsWith(Prefix, StringComparison.Ordinal) ? motionSet[Prefix.Length..] : null;
    /// <summary>The movements were painted at different sizes: how much each is drawn larger so that the head is the same as in the snarl.</summary>
    public static float SizeOf(string action) => action switch { "run" => 1.15f, "sleep" => .87f, "howl" => .9f, _ => 1 };
    /// <summary>"wolf" of "wolf_grey": those of one kind keep together whatever their colour.</summary>
    public static string KindOf(string beast) => beast.Split('_')[0];
}
