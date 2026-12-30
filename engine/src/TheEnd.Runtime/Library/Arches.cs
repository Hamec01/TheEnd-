namespace TheEnd.Runtime.Library;

/// <summary>The rock arch over a passage: one object of the library that stands on two legs. The legs stop a walker, the way between them is free.</summary>
public static class ArchKit
{
    public const string Pack = "telfaren-arch-v1";
    /// <summary>The legs as shares of the picture: the middle of each, half its width and half its depth.</summary>
    private static readonly (double X, double Y, double HalfX, double HalfY)[] Feet = [(.236, .905, .212, .075), (.877, .855, .108, .05)];
    public static bool Is(string? libraryId) => libraryId?.StartsWith("telfaren_arch_v1_", StringComparison.Ordinal) == true;
    /// <summary>Where the legs of an arch placed here stand, metres; X and Z are the middle of its picture.</summary>
    public static IEnumerable<(double X, double Z, double HalfWidth, double HalfDepth)> Legs(double x, double z, double width, double height, bool mirrored) =>
        Feet.Select(f => (x + (mirrored ? .5 - f.X : f.X - .5) * width, z + (f.Y - .5) * height, f.HalfX * width, f.HalfY * height));
}
