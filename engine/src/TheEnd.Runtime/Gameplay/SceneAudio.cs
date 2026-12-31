using System.Text.Json;
using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>Recorded scene lines and their measured durations. Unchanged words and speaker are required.</summary>
public sealed class SceneAudio
{
    public sealed record Clip(string SceneId, int LineIndex, string Speaker, string Text, string File, double Seconds);
    private readonly Dictionary<(string Scene, int Line), Clip> clips = [];
    public IReadOnlyCollection<Clip> Clips => clips.Values;
    public static SceneAudio Default { get; } = Load();

    private static SceneAudio Load()
    {
        using var stream = typeof(SceneAudio).Assembly.GetManifestResourceStream("SceneVoicePack.json");
        if (stream is null) return new("{\"clips\":[]}");
        using var reader = new StreamReader(stream); return new(reader.ReadToEnd());
    }

    public SceneAudio(string manifest)
    {
        using var json = JsonDocument.Parse(manifest);
        foreach (var line in json.RootElement.GetProperty("clips").EnumerateArray())
        {
            var file = line.GetProperty("file").GetString()!;
            var seconds = line.GetProperty("seconds").GetDouble();
            if (!file.StartsWith("lines/", StringComparison.Ordinal) || !file.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)
                || file.Contains("..", StringComparison.Ordinal) || file.Contains('\\') || file.Contains(':') || !double.IsFinite(seconds) || seconds is <= 0 or > 60) continue;
            var clip = new Clip(line.GetProperty("sceneId").GetString()!, line.GetProperty("lineIndex").GetInt32(),
                line.GetProperty("speakerCharacterId").GetString()!, line.GetProperty("text").GetString()!, file, seconds);
            if (DialogueAudio.Hash(clip.Text) != line.GetProperty("textSha256").GetString()) continue;
            clips[(clip.SceneId, clip.LineIndex)] = clip;
        }
    }

    public Clip? Find(SceneDefinition scene, int index) => index >= 0 && index < scene.Lines.Count && clips.TryGetValue((scene.Id, index), out var clip)
        && scene.Lines[index].SpeakerCharacterId == clip.Speaker && DialogueAudio.Hash(scene.Lines[index].Text) == DialogueAudio.Hash(clip.Text) ? clip : null;

    public double MinimumSeconds(SceneDefinition scene, int index) => Find(scene, index) is { } clip ? clip.Seconds + .25 : 0;
}

/// <summary>A walking story has its own channel: dialogue pauses it, cancellation stops it, repeated frames never replay it.</summary>
public sealed class SceneVoicePlayback(SceneAudio catalog)
{
    public enum Action { None, Start, Pause, Resume, Stop }
    public readonly record struct Cue(Action Operation, SceneAudio.Clip? Clip = null);
    private SceneAudio.Clip? current;
    private bool paused;

    public Cue Read(GameWorldState world, ProjectDocument project)
    {
        var state = world.Scene;
        var scene = state is null ? null : project.Scenes.FirstOrDefault(s => s.Id == state.SceneId);
        var clip = scene is null || state is null || state.Line < 1 ? null : catalog.Find(scene, (int)state.Line - 1);
        if (clip?.Speaker == (project.Gameplay?.PlayerCharacterId ?? world.Actors[0].CharacterId)) clip = null;
        if (clip is null) { var had = current is not null; Clear(); return new(had ? Action.Stop : Action.None); }
        var hold = state!.Paused == true || world.ActiveDialogue is not null || world.WaitingUntil is not null;
        if (clip != current)
        {
            var had = current is not null; Clear();
            if (hold) return new(had ? Action.Stop : Action.None);
            current = clip; return new(Action.Start, clip);
        }
        if (hold == paused) return new(Action.None);
        paused = hold; return new(hold ? Action.Pause : Action.Resume, clip);
    }

    public void Clear() { current = null; paused = false; }
}
