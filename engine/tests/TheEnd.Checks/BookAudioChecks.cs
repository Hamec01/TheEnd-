using System.Text.Json;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

static class BookAudioChecks
{
    public static void Run(Action<bool, string> check)
    {
        var book = new Book("letter", "Письмо", "sheet", 0, 0, 0, "", ["Первая страница.", "Вторая страница."]);
        var manifest = JsonSerializer.Serialize(new { clips = book.Pages.Select((text, pageIndex) => new { bookId = book.Id, pageIndex, text, textSha256 = DialogueAudio.Hash(text), file = $"pages/page_{pageIndex}.wav", seconds = 5 }) });
        var voice = new BookAudio(manifest);
        var first = voice.Read(book, 0);
        check(first.Changed && first.Clip?.PageIndex == 0 && !voice.Read(book, 0).Changed, "book audio: opening a page starts once, UI refresh cannot replay it");
        var next = voice.Read(book, 1);
        check(next.Changed && next.Clip?.PageIndex == 1, "book audio: turning selects the newly visible page");
        check(voice.Read(null, 0) == (true, null) && !voice.Read(null, 0).Changed, "book audio: closing interrupts and leaves no queued reading");
        check(voice.Read(book, 0).Clip?.PageIndex == 0, "book audio: reopening can read again, independently of first-read quest rewards");
        check(voice.Read(book with { Pages = ["Новый текст.", book.Pages[1]] }, 0) == (true, null), "book audio: edited page cannot play obsolete words");
        check(voice.Read(book with { Id = "another_letter" }, 0) == (true, null), "book audio: another book cannot borrow a matching text's voice");
        voice.Read(book, 0); check(voice.Read(book, 100) == (true, null), "book audio: missing pages stop reading");

        var path = Path.Combine(AppContext.BaseDirectory, "asset-packs", "book-voice-v1", "manifest.json");
        check(File.Exists(path), "book audio: the notebook's recording manifest is copied to runtime output");
        if (File.Exists(path))
        {
            var actual = new BookAudio(File.ReadAllText(path)); var notes = Books.Of(Books.MageNotes)!;
            check(notes.Pages.Count == 4 && Enumerable.Range(0, 4).All(i => actual.Read(notes, i).Clip is { } clip && clip.Text == notes.Pages[i] && File.Exists(Path.Combine(Path.GetDirectoryName(path)!, clip.File))), "book audio: all four real mage-note pages have matching text and playable files");
        }
    }
}
