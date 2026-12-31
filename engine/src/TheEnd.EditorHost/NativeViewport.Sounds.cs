using System.IO;
using Microsoft.Xna.Framework.Audio;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

namespace TheEnd.EditorHost;

/// <summary>The sounds of the game: <see cref="SoundCues"/> says what is heard, the files are in assets/sounds-v1, the music in <see cref="MusicBox"/>.</summary>
public sealed partial class NativeViewport
{
    private readonly SoundCues cues = new();
    private readonly MusicBox music = new();
    private readonly Dictionary<string, SoundEffect?> sounds = [];
    private readonly Dictionary<string, double> soundedAt = [];
    private readonly Queue<string> soundLog = new();
    private (string? Window, bool Talk, bool Shop, string? Body, string? Line)? openBefore;
    /// <summary>From 0 to 1, as the player has set them.</summary>
    public double SoundVolume { get; set; } = .8;
    public double MusicVolume { get => music.Volume; set => music.Volume = value; }
    /// <summary>What was heard lately and what plays, for checks.</summary>
    public object SoundState() => new { music = music.Playing, sounds = soundLog.ToArray() };

    private void ReadSounds(GameWorldState world, ProjectDocument project)
    {
        var hero = world.Actors[0];
        foreach (var cue in cues.Read(world)) if (world.WaitingUntil is not null) continue; else if (cue.Name == "step") Step(GroundUnder(project, hero.X, hero.Z), cue.Loud); else PlaySound(cue.Name, cue.Loud, cue.Pan, BlowSounds.Names.Contains(cue.Name) ? Random.Shared.NextDouble() * .24 - .12 : 0); // No two blows sound quite alike.
        // Where one has crawled to its beloved to die the sad tune goes round and round, softly, until the hero leaves the house.
        var here = Rooms.At(project, hero.X, hero.Z); if (here is not null && world.Actors.Any(a => a.Crawls == true && a.Action != "dead" && Rooms.At(project, a.X, a.Z)?.Id == here.Id)) mourns = here.Id; else if (mourns != here?.Id) mourns = null;
        music.Go(mourns is not null ? "title" : here is { Kind: "cave" } ? "cave" : "land", mourns is not null ? .45 : 1);
        // Windows over the map: opened, closed, or one gone over into another.
        var open = (PlayerWindow, world.ActiveDialogue is not null, world.ShopNpcId is not null, SearchedBody, world.ActiveDialogue?.NodeId); var was = openBefore; openBefore = open; if (was is not { } old || old == open) return;
        static bool Any((string? Window, bool Talk, bool Shop, string? Body, string? Line) o) => o.Window is not null || o.Talk || o.Shop || o.Body is not null;
        if (Any(open) != Any(old)) PlaySound(Any(open) ? "open" : "close"); else PlaySound(old.Talk && open.Item2 ? "click" : "tab");
    }
    /// <summary>A footfall. Snow is taken for sand and shallow water for mud until they have recordings of their own.</summary>
    private void Step(string look, double loud)
    {
        var (name, count) = look switch { GroundLook.Grass => ("grass", 2), GroundLook.Sand or GroundLook.Snow => ("sand", 3), GroundLook.Stone => ("stone", 2), _ => ("dirt", 2) };
        PlaySound($"step_{name}_{Random.Shared.Next(count) + 1}", loud, 0, Random.Shared.NextDouble() * .24 - .12);
    }
    /// <summary>A recorded sound, or one of the doors', worked out here until they have recordings. A computer without sound stays silent.</summary>
    public void PlaySound(string name, double loud = 1, double pan = 0, double pitch = 0)
    {
        // The same thing said twice at once is one sound.
        if (soundedAt.TryGetValue(name, out var then) && feelNow - then is >= 0 and < .12) return;
        soundedAt[name] = feelNow; soundLog.Enqueue(name); if (soundLog.Count > 60) soundLog.Dequeue();
        try
        {
            if (!sounds.TryGetValue(name, out var sound))
            {
                sounds[name] = null; // One that cannot be read is not tried again.
                var file = Path.Combine(AppContext.BaseDirectory, "asset-packs", "sounds-v1", name + ".wav");
                sounds[name] = sound = File.Exists(file) ? SoundEffect.FromFile(file) : BlowSounds.Names.Contains(name) ? new(BlowSounds.Make(name), DoorSounds.Rate, AudioChannels.Mono) : name is "creak" or "slam" or "locked" or "knock" or "crack" or "smash" or "hammer" or "hoe" or "sow" or "scythe" or "flail" or "quern" ? new(DoorSounds.Make(name), DoorSounds.Rate, AudioChannels.Mono) : null;
            }
            if (SoundVolume > 0) sound?.Play((float)Math.Clamp(loud * SoundVolume, 0, 1), (float)pitch, (float)pan);
        }
        catch (Exception error) when (error is NoAudioHardwareException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or DllNotFoundException or TypeInitializationException or SharpDX.SharpDXException) { }
    }
    private void SilenceGame() { cues.Clear(); openBefore = null; mourns = null; crawlLeft = LastCrawl = null; music.Go(null); }
    private string? mourns;
}
