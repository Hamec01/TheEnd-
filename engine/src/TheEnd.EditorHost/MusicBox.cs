using System.IO;
using System.Windows.Media;
using System.Windows.Threading;

namespace TheEnd.EditorHost;

/// <summary>
/// Music while a game goes on: the pieces of a folder in a random order, each flowing into the next. A change of place (the land, a cave) changes the folder.
/// The pieces are read from the disk as they play. Without them, or where Windows cannot play them, the game is silent.
/// </summary>
public sealed class MusicBox
{
    /// <summary>Seconds one piece takes to give way to another.</summary>
    private const double Fade = 4;
    /// <summary>The recordings are far louder than the sounds; full volume on the slider is this part of theirs.</summary>
    private const double Full = .5;
    private sealed class Voice { public required MediaPlayer Player; public required string File; public double Share, Loud = 1; public bool Leaving; }
    private readonly List<Voice> voices = [];
    private readonly List<string> queue = [];
    private readonly HashSet<string> broken = [];
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private string? place, lastFile; private double loud = 1; private DateTime before;
    public double Volume { get; set; } = .6;
    /// <summary>What plays now, for checks.</summary>
    public string? Playing => voices.LastOrDefault(v => !v.Leaving) is { } v ? $"{Path.GetFileName(v.File)} {v.Player.Position.TotalSeconds:0.0} {v.Player.Volume:0.00}" : null;
    public static string Folder => Path.Combine(AppContext.BaseDirectory, "asset-packs", "music");

    public MusicBox() => timer.Tick += (_, _) => Tick();

    /// <summary>The place whose music is wanted: a folder name, or null for silence; and how loud beside its usual.</summary>
    public void Go(string? to, double at = 1)
    {
        if (to == place) return;
        place = to; loud = at; queue.Clear(); foreach (var voice in voices) voice.Leaving = true;
        if (to is not null) Next();
        before = DateTime.UtcNow; timer.Start();
    }
    private void Next()
    {
        if (place is null) return;
        if (queue.Count == 0)
        {
            var folder = Path.Combine(Folder, place);
            queue.AddRange((Directory.Exists(folder) ? Directory.GetFiles(folder, "*.mp3") : []).Where(f => !broken.Contains(f)).OrderBy(_ => Random.Shared.Next()));
            // The same piece twice running is heard at once.
            if (queue.Count > 1 && queue[0] == lastFile) { queue.RemoveAt(0); queue.Add(lastFile!); }
            if (queue.Count == 0) return;
        }
        var file = queue[0]; queue.RemoveAt(0); lastFile = file;
        var voice = new Voice { Player = new MediaPlayer { Volume = 0 }, File = file, Loud = loud };
        voice.Player.MediaEnded += (_, _) => Leave(voice);
        voice.Player.MediaFailed += (_, _) => { broken.Add(file); Leave(voice); };
        voice.Player.Open(new Uri(file)); voice.Player.Play(); voices.Add(voice);
    }
    /// <summary>A piece ended or could not be read: another comes, unless one has already begun.</summary>
    private void Leave(Voice voice)
    {
        voice.Player.Close(); voices.Remove(voice);
        if (!voice.Leaving && voices.All(v => v.Leaving)) Next();
    }
    private void Tick()
    {
        var now = DateTime.UtcNow; var step = Math.Clamp((now - before).TotalSeconds, 0, .5) / Fade; before = now;
        foreach (var voice in voices.ToList())
        {
            if (!voice.Leaving && voice.Player.NaturalDuration is { HasTimeSpan: true } whole && whole.TimeSpan - voice.Player.Position < TimeSpan.FromSeconds(Fade)) { voice.Leaving = true; Next(); }
            voice.Share = Math.Clamp(voice.Share + (voice.Leaving ? -step : step), 0, 1); voice.Player.Volume = voice.Share * voice.Loud * Volume * (voice.File.Contains($"{Path.DirectorySeparatorChar}title{Path.DirectorySeparatorChar}") ? 1 : Full);
            if (voice is { Leaving: true, Share: <= 0 }) { voice.Player.Close(); voices.Remove(voice); }
        }
        if (place is null && voices.Count == 0) timer.Stop();
    }
    public void Close() { timer.Stop(); place = null; foreach (var voice in voices) voice.Player.Close(); voices.Clear(); }
}
