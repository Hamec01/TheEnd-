using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>Only explicitly recorded player-facing lines. A changed text can never play an obsolete recording.</summary>
public sealed class DialogueAudio
{
    private readonly Dictionary<(string Dialogue, string Node, string Text), string> lines = [];
    private readonly Dictionary<string, string> merchantLines = [], questEvents = [];
    private (string Dialogue, string Node, string Npc, string Text, string? Speaker)? previous;

    public DialogueAudio(string manifest)
    {
        using var json = JsonDocument.Parse(manifest);
        foreach (var clip in json.RootElement.GetProperty("clips").EnumerateArray())
        {
            var file = clip.GetProperty("file").GetString()!;
            // Paths in the pack are relative WAVs, never arbitrary local files.
            if (!file.StartsWith("lines/", StringComparison.Ordinal) || !file.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)
                || file.Contains("..", StringComparison.Ordinal) || file.Contains('\\') || file.Contains(':')) continue;
            var hash = clip.GetProperty("textSha256").GetString()!;
            foreach (var binding in clip.GetProperty("bindings").EnumerateArray())
            {
                if (binding.GetProperty("kind").GetString() == "dialogue_node")
                    lines[(binding.GetProperty("dialogueId").GetString()!, binding.GetProperty("nodeId").GetString()!, hash)] = file;
                else if (binding.GetProperty("kind").GetString() is "merchant_event_text" or "merchant_template") merchantLines[hash] = file;
                else if (binding.GetProperty("kind").GetString() == "quest_talk_fallback") questEvents[hash] = file;
            }
        }
    }

    public static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.Trim())));

    /// <summary>Changed means stop the previous voice, including an unrecorded node or a closed dialogue. Same frame never replays.</summary>
    public (bool Changed, string? File) Read(ActiveDialogueState? talk)
    {
        (string, string, string, string, string?)? key = talk is null ? null : (talk.DialogueId, talk.NodeId, talk.NpcId, talk.Text, talk.SpeakerId);
        if (key == previous) return (false, null);
        previous = key;
        return (true, talk is null || talk.SpeakerId == GameWorld.PlayerId ? null : lines.GetValueOrDefault((talk.DialogueId, talk.NodeId, Hash(talk.Text)))
            ?? (talk.DialogueId == GameWorld.StableTalk ? merchantLines.GetValueOrDefault(Hash(talk.Text)) : null));
    }

    public string? ReadEvent(GameEvent line, bool activeMerchant)
    {
        // Ambient NPC conversations are "say". They never reach this bank.
        if (line.Kind != "dialogue" && !(activeMerchant && line.Kind == "error")) return null;
        var colon = line.Text.IndexOf(": ", StringComparison.Ordinal);
        if (colon < 0) return null;
        var hash = Hash(line.Text[(colon + 2)..]);
        return line.Kind == "dialogue" ? questEvents.GetValueOrDefault(hash) ?? merchantLines.GetValueOrDefault(hash)
            : merchantLines.GetValueOrDefault(hash);
    }

    public void Clear() => previous = null;
}

public static class WeatherAudio
{
    public static double ForestLevel(string? cover, double rain, Shelter shelter, bool cave = false, double hour = 12)
    {
        if (cave || cover is null || !TerrainCovers.Rows.TryGetValue(cover, out var rows) || !rows.Any(r => r.Plants.Any(p => p.Group == "trees"))) return 0;
        return .5 * (1 - Math.Clamp(rain, 0, 1) * .75) * (shelter == Shelter.Open ? 1 : .15) * (hour is >= 6 and < 21 ? 1 : .2);
    }
    public static (double Rain, double Wind) Levels(double rain, Shelter shelter, bool cave = false)
    {
        rain = double.IsFinite(rain) ? Math.Clamp(rain, 0, 1) : 0;
        if (cave) return (0, 0);
        var exposure = shelter switch { Shelter.Open => 1.0, Shelter.Roof => .25, _ => .08 };
        return (.65 * rain * exposure, .15 * (1 - rain * .5) * exposure);
    }
}
