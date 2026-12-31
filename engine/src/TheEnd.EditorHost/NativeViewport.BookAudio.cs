using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework.Audio;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

namespace TheEnd.EditorHost;

public sealed partial class NativeViewport
{
    private BookAudio? bookAudio;
    private bool bookAudioLoaded;
    private Book? readingBook;
    private int readingBookPage;
    private SoundEffect? bookSound;
    private SoundEffectInstance? bookVoice;
    private string? bookVoiceFile;

    /// <summary>Called after the page's text is built. Playback starts on the map's next displayed frame.</summary>
    public void SetBookReading(Book book, int page) { readingBook = book; readingBookPage = page; }
    private bool IsBookReading => PlayerWindow == "reading" && readingBook is not null;

    private void ReadBookAudio()
    {
        try
        {
            if (!bookAudioLoaded)
            {
                bookAudioLoaded = true;
                var manifest = Path.Combine(AppContext.BaseDirectory, "asset-packs", "book-voice-v1", "manifest.json");
                if (File.Exists(manifest)) bookAudio = new(File.ReadAllText(manifest));
            }
            var cue = bookAudio?.Read(IsBookReading ? readingBook : null, readingBookPage);
            if (cue is { Changed: true })
            {
                StopBookVoice();
                if (cue.Value.Clip is { } clip)
                {
                    var file = Path.Combine(AppContext.BaseDirectory, "asset-packs", "book-voice-v1", clip.File.Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(file))
                    {
                        bookSound = SoundEffect.FromFile(file); bookVoice = bookSound.CreateInstance();
                        bookVoice.Volume = (float)Math.Clamp(SoundVolume, 0, 1); bookVoice.Play(); bookVoiceFile = clip.File;
                        soundLog.Enqueue("book:" + clip.File); if (soundLog.Count > 60) soundLog.Dequeue();
                    }
                }
            }
            if (bookVoice is { } voice)
            {
                voice.Volume = (float)Math.Clamp(SoundVolume, 0, 1);
                if (voice.State == Microsoft.Xna.Framework.Audio.SoundState.Stopped) StopBookVoice();
            }
        }
        catch (Exception error) when (AudioFailure(error) || error is JsonException or KeyNotFoundException) { StopBookVoice(); }
    }

    private void StopBookVoice()
    {
        bookVoice?.Stop(); bookVoice?.Dispose(); bookVoice = null;
        bookSound?.Dispose(); bookSound = null; bookVoiceFile = null;
    }

    private void CloseBookReading() { StopBookVoice(); readingBook = null; bookAudio?.Clear(); }
}
