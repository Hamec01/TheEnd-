using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework.Audio;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

namespace TheEnd.EditorHost;

public sealed partial class NativeViewport
{
    private readonly Dictionary<string, int> variants = [];
    private DialogueAudio? dialogueAudio;
    private bool dialogueAudioRead;
    private SoundEffect? spokenSound;
    private SoundEffectInstance? spokenVoice, rainVoice, windVoice, forestVoice;
    private GameEvent? voicedEvent;
    private bool voiceEventsReady;
    private string? voiceShop;
    private ProjectDocument? audioProject;
    private ShelterMap? audioShelter;
    private double weatherSoundAt, rainLoud, windLoud, forestLoud;
    private string? spokenFile;

    private static bool AudioFailure(Exception error) => error is NoAudioHardwareException or IOException or UnauthorizedAccessException
        or InvalidOperationException or ArgumentException or DllNotFoundException or TypeInitializationException or SharpDX.SharpDXException;

    private string RecordedVariation(string name)
    {
        var (family, count) = name switch
        {
            "hit" or "hit_heavy" or "punch" => ("impact_body", 4),
            "clang" or "parry" => ("impact_metal", 4),
            "pain_male" or "pain_female" => (name, 4),
            "hare_death" => (name, 2),
            _ => (name, 0)
        };
        if (count == 0) return name switch { "creak" => "door_open", "slam" => "door_close", _ => name };
        var last = variants.GetValueOrDefault(family, -1);
        var index = Random.Shared.Next(last < 0 ? count : count - 1); if (index >= last && last >= 0) index++;
        variants[family] = index;
        return family + "_" + (index + 1);
    }

    private SoundEffect? GameSound(string name)
    {
        if (sounds.TryGetValue(name, out var existing)) return existing;
        sounds[name] = null;
        var file = Path.Combine(AppContext.BaseDirectory, "asset-packs", "sounds-v1", name + ".wav");
        var sound = File.Exists(file) ? SoundEffect.FromFile(file)
            : BlowSounds.Names.Contains(name) ? new SoundEffect(BlowSounds.Make(name), DoorSounds.Rate, AudioChannels.Mono)
            : name is "creak" or "slam" or "locked" or "knock" or "crack" or "smash" or "hammer" or "hoe" or "sow" or "scythe" or "flail" or "quern" ? new SoundEffect(DoorSounds.Make(name), DoorSounds.Rate, AudioChannels.Mono) : null;
        sounds[name] = sound;
        return sound;
    }

    private void ReadDialogueAudio(GameWorldState world)
    {
        try
        {
            if (!dialogueAudioRead)
            {
                dialogueAudioRead = true;
                var manifest = Path.Combine(AppContext.BaseDirectory, "asset-packs", "quest-voice-v1", "manifest.json");
                if (File.Exists(manifest)) dialogueAudio = new(File.ReadAllText(manifest));
            }
            var from = !voiceEventsReady ? world.Log.Count : voicedEvent is null ? 0 : world.Log.FindLastIndex(e => e == voicedEvent) + 1;
            voiceEventsReady = true;
            if (world.Log.Count > 0) voicedEvent = world.Log[^1];
            if (IsBookReading) { StopSpokenAudio(); dialogueAudio?.Clear(); return; }
            var shop = world.ShopNpcId ?? world.StableNpcId;
            if (voiceShop is not null && voiceShop != shop && world.ActiveDialogue is null) StopSpokenAudio();
            voiceShop = shop;
            var cue = dialogueAudio?.Read(world.WaitingUntil is null ? world.ActiveDialogue : null);
            if (cue is { Changed: true })
            {
                StopSpokenAudio();
                if (cue.Value.File is { } relative)
                {
                    StartSpokenAudio(relative);
                }
            }
            if (world.ActiveDialogue is null && world.WaitingUntil is null)
                for (var i = from; i < world.Log.Count; i++)
                    if (dialogueAudio?.ReadEvent(world.Log[i], shop is not null) is { } recorded) StartSpokenAudio(recorded);
            if (spokenVoice is { } voice)
            {
                voice.Volume = (float)Math.Clamp(SoundVolume, 0, 1);
                if (voice.State == Microsoft.Xna.Framework.Audio.SoundState.Stopped) StopSpokenAudio();
            }
        }
        catch (Exception error) when (AudioFailure(error) || error is JsonException or KeyNotFoundException)
        { StopSpokenAudio(); }
    }

    private void StartSpokenAudio(string relative)
    {
        StopSpokenAudio();
        var file = Path.Combine(AppContext.BaseDirectory, "asset-packs", "quest-voice-v1", relative.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(file)) return;
        spokenSound = SoundEffect.FromFile(file); spokenVoice = spokenSound.CreateInstance();
        spokenFile = relative; spokenVoice.Volume = (float)Math.Clamp(SoundVolume, 0, 1); spokenVoice.Play();
        soundLog.Enqueue("voice:" + relative); if (soundLog.Count > 60) soundLog.Dequeue();
    }

    private void StopSpokenAudio()
    {
        spokenVoice?.Stop(); spokenVoice?.Dispose(); spokenVoice = null;
        spokenSound?.Dispose(); spokenSound = null; spokenFile = null;
    }

    private void ReadWeatherAudio(GameWorldState world, ProjectDocument project)
    {
        try
        {
            if (SoundVolume <= 0) { StopWeatherAudio(); return; }
            if (audioProject?.Id != project.Id || audioProject.Revision != project.Revision) { audioProject = project; audioShelter = new(project); }
            var hero = world.Actors[0];
            var shelter = audioShelter!.At(hero.X, hero.Z);
            var levels = WeatherAudio.Levels(world.Rain ?? 0, shelter, Rooms.At(project, hero.X, hero.Z)?.Kind == "cave");
            var dt = weatherSoundAt == 0 ? 1.0 / 30 : Math.Clamp(feelNow - weatherSoundAt, 0, .1); weatherSoundAt = feelNow;
            var ambience = SoundVolume * (spokenVoice?.State == Microsoft.Xna.Framework.Audio.SoundState.Playing || storyVoice?.State == Microsoft.Xna.Framework.Audio.SoundState.Playing || bookVoice?.State == Microsoft.Xna.Framework.Audio.SoundState.Playing ? .3 : 1);
            var rain = world.WaitingUntil is null ? levels.Rain * ambience : 0;
            var wind = world.WaitingUntil is null ? levels.Wind * ambience : 0;
            var forest = world.WaitingUntil is null ? WeatherAudio.ForestLevel(covers?.CoverAt(hero.X, hero.Z), world.Rain ?? 0, shelter, Rooms.At(project, hero.X, hero.Z)?.Kind == "cave", world.WorldHour ?? 12) * ambience : 0;
            rainLoud += (rain - rainLoud) * Math.Min(1, dt * 3);
            windLoud += (wind - windLoud) * Math.Min(1, dt * 3);
            forestLoud += (forest - forestLoud) * Math.Min(1, dt * 1.5);
            Loop(ref rainVoice, "rain_loop", rainLoud);
            Loop(ref windVoice, "wind_loop", windLoud);
            Loop(ref forestVoice, "forest_loop", forestLoud);
        }
        catch (Exception error) when (AudioFailure(error)) { StopWeatherAudio(); }
    }

    private void Loop(ref SoundEffectInstance? voice, string name, double volume)
    {
        if (volume < .001)
        {
            voice?.Stop(); voice?.Dispose(); voice = null; return;
        }
        if (voice is null && GameSound(name) is { } sound)
        {
            voice = sound.CreateInstance(); voice.IsLooped = true;
            voice.Volume = (float)Math.Clamp(volume, 0, 1); voice.Play();
        }
        if (voice is not null) voice.Volume = (float)Math.Clamp(volume, 0, 1);
    }

    private void StopWeatherAudio()
    {
        rainVoice?.Stop(); rainVoice?.Dispose(); rainVoice = null;
        windVoice?.Stop(); windVoice?.Dispose(); windVoice = null;
        forestVoice?.Stop(); forestVoice?.Dispose(); forestVoice = null;
        rainLoud = windLoud = forestLoud = weatherSoundAt = 0; audioProject = null; audioShelter = null;
    }

    private void StopContinuousAudio() { StopSpokenAudio(); StopStoryAudio(); CloseBookReading(); storyPlayback.Clear(); dialogueAudio?.Clear(); voicedEvent = null; voiceEventsReady = false; voiceShop = null; StopWeatherAudio(); }
}
