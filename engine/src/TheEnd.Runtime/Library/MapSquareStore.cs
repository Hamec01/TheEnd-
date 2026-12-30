using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// Finished squares of the map on disk, so that the next start reads them instead of painting the land again. A square is found by
/// everything that went into its picture; when any of it changes the name is another one, and an old picture can never come back.
/// The folder may be deleted at any time: the squares are only painted again.
/// </summary>
public sealed class MapSquareStore(string folder, long limit)
{
    private const int Magic = 0x31515354, Head = 13, Sum = 16; // "TSQ1"; magic, alpha, levels, length
    public static readonly string DefaultFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TheEnd", "cache", "map-v1");

    /// <summary>The name of a text of any length: the same in every run of the program.</summary>
    public static string NameOf(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>What all squares have in common: the code that paints them and the pictures it paints with.</summary>
    public static string Look(IEnumerable<string> files, IEnumerable<string> notes, params Assembly[] painters)
    {
        var text = new StringBuilder();
        foreach (var painter in painters) text.Append(painter.ManifestModule.ModuleVersionId).Append('|');
        foreach (var file in files.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
        {
            var info = new FileInfo(file); text.Append(info.FullName.ToLowerInvariant()).Append('|');
            if (info.Exists) text.Append(info.Length).Append('|').Append(info.LastWriteTimeUtc.Ticks); text.Append('\n');
        }
        foreach (var note in notes) text.Append(note).Append('\n');
        return NameOf(text.ToString());
    }

    private static readonly ConditionalWeakTable<TerrainStroke, string> strokes = [];
    /// <summary>All that is written in a stroke, short. A stroke never changes: an edit makes a new one.</summary>
    internal static string NameOf(TerrainStroke stroke) => strokes.GetValue(stroke, s => Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(s)).AsSpan(0, 16)));

    private string FileOf(string name) => Path.Combine(folder, name[..2], name + ".sq");

    /// <summary>The finished picture and its smaller copies; null when there is none or the file is damaged.</summary>
    public (bool Alpha, List<byte[]> Pictures)? Read(string name)
    {
        var file = FileOf(name);
        try
        {
            if (!File.Exists(file)) return null;
            var bytes = File.ReadAllBytes(file); if (bytes.Length < Head + Sum || BitConverter.ToInt32(bytes, 0) != Magic || BitConverter.ToInt32(bytes, 9) != bytes.Length) return null;
            if (!SHA256.HashData(bytes.AsSpan(0, bytes.Length - Sum)).AsSpan(0, Sum).SequenceEqual(bytes.AsSpan(bytes.Length - Sum))) return null;
            var pictures = new List<byte[]>(); var at = Head;
            for (var left = BitConverter.ToInt32(bytes, 5); left > 0; left--) { var length = BitConverter.ToInt32(bytes, at); pictures.Add(bytes.AsSpan(at + 4, length).ToArray()); at += 4 + length; }
            // The squares not used for the longest are thrown away first.
            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromHours(12)) File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
            return (bytes[4] == 1, pictures);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    /// <summary>Keeps a finished picture. A full or locked disk is no trouble: the square is painted again next time.</summary>
    public void Write(string name, bool alpha, IReadOnlyList<byte[]> pictures)
    {
        var bytes = new byte[Head + pictures.Sum(p => 4 + p.Length) + Sum]; var at = Head;
        BitConverter.TryWriteBytes(bytes, Magic); bytes[4] = alpha ? (byte)1 : (byte)0; BitConverter.TryWriteBytes(bytes.AsSpan(5), pictures.Count); BitConverter.TryWriteBytes(bytes.AsSpan(9), bytes.Length);
        foreach (var picture in pictures) { BitConverter.TryWriteBytes(bytes.AsSpan(at), picture.Length); picture.CopyTo(bytes, at + 4); at += 4 + picture.Length; }
        SHA256.HashData(bytes.AsSpan(0, at)).AsSpan(0, Sum).CopyTo(bytes.AsSpan(at));
        var file = FileOf(name); var part = file + "." + Guid.NewGuid().ToString("N") + ".part";
        try { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllBytes(part, bytes); File.Move(part, file, true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { try { File.Delete(part); } catch (Exception again) when (again is IOException or UnauthorizedAccessException) { } }
    }

    /// <summary>Over the limit the squares not used for the longest go, down to three quarters of it. Only files of this store are touched.</summary>
    public void Trim()
    {
        try
        {
            if (!Directory.Exists(folder)) return;
            foreach (var part in new DirectoryInfo(folder).EnumerateFiles("*.part", SearchOption.AllDirectories)) if (DateTime.UtcNow - part.LastWriteTimeUtc > TimeSpan.FromHours(1)) part.Delete();
            var files = new DirectoryInfo(folder).EnumerateFiles("*.sq", SearchOption.AllDirectories).OrderBy(f => f.LastWriteTimeUtc).ToList(); var total = files.Sum(f => f.Length); if (total <= limit) return;
            foreach (var file in files) { if (total <= limit * 3 / 4) break; total -= file.Length; file.Delete(); }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
