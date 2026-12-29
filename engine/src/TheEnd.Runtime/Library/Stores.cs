namespace TheEnd.Runtime.Library;

/// <summary>Buildings where a village keeps what it has.</summary>
public static class Stores
{
    /// <summary>Whether a building of the library, by its id, is the common barn of a village.</summary>
    public static bool IsBarn(string? libraryId) => libraryId is not null && (libraryId.Contains("granary", StringComparison.Ordinal) || libraryId.Contains("seed_store", StringComparison.Ordinal) || libraryId.Contains("_barn", StringComparison.Ordinal));
}
