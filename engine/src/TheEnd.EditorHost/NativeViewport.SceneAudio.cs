using System.IO;
using Microsoft.Xna.Framework.Audio;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

namespace TheEnd.EditorHost;

public sealed partial class NativeViewport
{
    private readonly SceneVoicePlayback storyPlayback = new(SceneAudio.Default);
    private SoundEffect? storySound;
    private SoundEffectInstance? storyVoice;
    private string? storyActor, storyFile;

    private void ReadSceneAudio(GameWorldState world, ProjectDocument project)
    {
        try
        {
            var cue = storyPlayback.Read(world, project);
            switch (cue.Operation)
            {
                case SceneVoicePlayback.Action.Stop: StopStoryAudio(); break;
                case SceneVoicePlayback.Action.Start when cue.Clip is { } clip:
                    StopStoryAudio();
                    var file = Path.Combine(AppContext.BaseDirectory, "asset-packs", "scene-voice-v1", clip.File.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(file)) break;
                    storySound = SoundEffect.FromFile(file); storyVoice = storySound.CreateInstance();
                    storyVoice.Volume = (float)Math.Clamp(SoundVolume, 0, 1); storyVoice.Play(); storyFile = clip.File;
                    storyActor = world.Actors.FirstOrDefault(a => a.CharacterId == clip.Speaker)?.Id;
                    if (storyActor is not null) Bubble(storyActor, clip.Text, false, Math.Max(clip.Seconds + .25, world.Scene?.Rest ?? 0));
                    soundLog.Enqueue("story:" + clip.File); if (soundLog.Count > 60) soundLog.Dequeue();
                    break;
                case SceneVoicePlayback.Action.Pause:
                    storyVoice?.Pause(); if (storyActor is not null) bubbles.Remove(storyActor); break;
                case SceneVoicePlayback.Action.Resume when cue.Clip is { } resumed:
                    storyVoice?.Resume();
                    if (storyActor is not null) Bubble(storyActor, resumed.Text, false, Math.Max(.25, world.Scene?.Rest ?? 0));
                    break;
            }
            if (storyVoice is { } voice)
            {
                voice.Volume = (float)Math.Clamp(SoundVolume, 0, 1);
                if (voice.State == Microsoft.Xna.Framework.Audio.SoundState.Stopped) StopStoryAudio();
            }
        }
        catch (Exception error) when (AudioFailure(error)) { StopStoryAudio(); }
    }

    private void StopStoryAudio()
    {
        storyVoice?.Stop(); storyVoice?.Dispose(); storyVoice = null;
        storySound?.Dispose(); storySound = null; storyFile = null;
        if (storyActor is not null) bubbles.Remove(storyActor); storyActor = null;
    }
}
