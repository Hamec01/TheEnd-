using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>What can be read: a book opens on two pages, a sheet and a papyrus on one. The first reading teaches something.</summary>
/// <param name="Look">book, sheet or papyrus: the picture under the words.</param>
public sealed record Book(string Id, string Title, string Look, long Xp, long Price, long Grams, string About, IReadOnlyList<string> Pages);

/// <summary>The books of the world. The words follow the lore; the pictures come from books-v1 when they are painted.</summary>
public static class Books
{
    public const string Orcs = "book_orcs", FireRecipe = "sheet_fire_mix", Daughters = "papyrus_daughters", MageNotes = "q_mage_notebook";
    /// <summary>What the project itself has as a thing and is read here: not among the goods of the world.</summary>
    private static readonly Book Notes = new(MageNotes, "Записки мага", "sheet", 0, 0, 0, "",
    [
        "О Милесана, я найду способ оживить тебя.\n\nСорок лет прошло... А я, кажется, вот-вот нашёл то, что искал.\n\nГоворят, есть некий Хозяин, и он может воскрешать мёртвых.",
        "Нужно просто схватить тебя, посадить в клетку... Не надолго. Ради твоего же блага!\n\nОтплыть в край огненных теней, и там нам подарят второй шанс, который у нас отняли.",
        "Я нанял одного из лучших наёмников, его зовут Лорик. Отдал последние деньги за корабль...\n\nЛюбимая, скоро мы будем вместе.",
        "Дальше листы слиплись.\n\nНа последнем нарисована лилия, а под ней слова исцеления, каким учат в Школе Жизни."
    ]);
    public static readonly IReadOnlyList<Book> All =
    [
        new(Orcs, "Об орках", "book", 30, 14, 700, "Потёртая книга. Внутри рука гнома: буквы крупные, поля в пятнах эля.",
        [
            "ОБ ОРКАХ\n\nИз записей Бромбли, гнома.\nГод неясен.",
            "Орки вышли из древа Террагона. В начале они не ели мяса и не убивали никого из зверей, хотя сила в них была огромная.",
            "Именно орки первыми стали растить ягоды, сажать яблони и засевать землю. Об этом теперь не любят вспоминать.",
            "Первым из орков живое существо убил Торгар. Он не хотел этого и просил у Террагона прощения. Я был рядом и видел его лицо.",
            "Вторым стал Гурлок, тот самый, что полюбил Элиссиану, дочь Аэндора. Он убил эльфа.\n\nГолоса не оставляли его до конца дней.",
            "Говорят, когда орк убивает эльфа, зло торжествует, и орк меняется навсегда.\n\nПро самих эльфов такого не скажешь. У них с этим трудностей не было."
        ]),
        new(FireRecipe, "Листок с рецептом", "sheet", 10, 4, 20, "Сложенный вчетверо листок, край обгорел.",
        [
            "ОГНЕННАЯ СМЕСЬ\n\nЖир — одна мера.\nОгнесемя — одна мера.\n\nМешать на холоде! Набить в глиняный горшочек, вставить фитиль.\n\nБросать подальше от себя. Бороду жалко."
        ]),
        new(Daughters, "Папирус о дочерях короля", "papyrus", 20, 20, 60, "Хрупкий свиток. Краска местами осыпалась.",
        [
            "Год 845.\n\nДочери Аэндора покинули отчий дом и ушли к оркам. С ними ушли сотни высших эльфиек. Никто их не уводил: они выбрали сами.",
            "Год 846.\n\nАэндор пришёл говорить с вождями. Разговор кончился кровью: пал Торгар.\n\nС того дня мира между эльфами и орками не было."
        ])
    ];
    public static Book? Of(string? id) => id == MageNotes ? Notes : All.FirstOrDefault(b => b.Id == id);
    public static bool Is(string id) => Of(id) is not null;
    public static readonly IReadOnlyList<ItemDefinition> Items = [.. All.Select(b => new ItemDefinition { Id = b.Id, Name = b.Title, Kind = "material", Price = b.Price, MassGrams = b.Grams, Description = b.About })];
    private static string? File(string pack, string name) => Path.Combine(AppContext.BaseDirectory, "asset-packs", pack, name + ".png") is var file && System.IO.File.Exists(file) ? file : null;
    /// <summary>Its picture for the bag: its own, or that of its kind, or the mage's notebook until there is one.</summary>
    public static string? IconOf(string id) => id != MageNotes && Of(id) is { } book ? File("books-v1", "icon_" + id) ?? File("books-v1", "icon_" + book.Look) ?? File("books-v1", "mage_notebook") : id == MageNotes ? File("books-v1", "mage_notebook") : null;
    /// <summary>Six frames of a leaf turning, in a row.</summary>
    public static string? TurnStrip => File("books-v1", "book_turn");
    /// <summary>The open book, the sheet or the papyrus to write upon.</summary>
    public static string? PageOf(Book book) => File("books-v1", "open_" + book.Look);
}
