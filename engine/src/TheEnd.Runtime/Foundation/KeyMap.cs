namespace TheEnd.Runtime.Foundation;

public readonly record struct KeyChord(int Key, bool Ctrl, bool Shift);
public sealed record EditorCommandInfo(string Id, string Title, string DefaultKeys);

/// <summary>
/// The editor's shortcuts: one table instead of keys spread through the code. Game keys (Q W E R Z S in play) are another context and do not conflict with these:
/// in the game the map hands them to the game before this table is asked.
/// </summary>
public sealed class KeyMap
{
    public static readonly IReadOnlyList<EditorCommandInfo> Commands =
    [
        new("gizmo.move", "Двигать", "W"), new("gizmo.rotate", "Вращать", "E"), new("gizmo.scale", "Масштаб", "R"), new("tool.select", "Инструмент выбора", "Q"),
        new("mode.collider", "Правка коллизии", "C"), new("mode.zones", "Зоны", "Z"), new("camera.focus", "К выделенному", "F"),
        new("edit.delete", "Удалить", "Del"), new("edit.duplicate", "Дублировать", "Ctrl+D"), new("edit.copy", "Копировать", "Ctrl+C"), new("edit.cut", "Вырезать", "Ctrl+X"), new("edit.paste", "Вставить", "Ctrl+V"),
        new("edit.group", "Сгруппировать", "Ctrl+G"), new("edit.ungroup", "Разгруппировать", "Ctrl+Shift+G"),
        new("edit.undo", "Отменить", "Ctrl+Z"), new("edit.redo", "Повторить", "Ctrl+Y"), new("edit.redo2", "Повторить (второй вариант)", "Ctrl+Shift+Z"),
        new("project.save", "Сохранить", "Ctrl+S"), new("play.start", "Играть", "F5"), new("play.stop", "Стоп", "Shift+F5"), new("help.keys", "Справка", "F1")
    ];
    /// <summary>These work wherever the keyboard is, also from a panel. The rest need the map in focus, so typing in a field never triggers them.</summary>
    public static readonly IReadOnlySet<string> Global = new HashSet<string> { "edit.undo", "edit.redo", "project.save", "play.start", "play.stop", "help.keys" };
    /// <summary>The map and the game use these themselves: Space holds the camera, Esc cancels, Tab opens the game panel, Alt paints.</summary>
    private static readonly HashSet<int> Reserved = [0x20, 0x1B, 0x09, 0x12];

    private readonly Dictionary<string, KeyChord> byCommand = new(StringComparer.Ordinal);
    private readonly Dictionary<KeyChord, string> byChord = [];
    public IReadOnlyDictionary<string, string> Overrides { get; }

    private KeyMap(IReadOnlyDictionary<string, string> overrides)
    {
        Overrides = overrides;
        foreach (var command in Commands)
        {
            var chord = Parse(overrides.TryGetValue(command.Id, out var own) ? own : command.DefaultKeys)!.Value;
            byCommand[command.Id] = chord; byChord[chord] = command.Id;
        }
    }
    public static KeyMap Default { get; } = new(new Dictionary<string, string>());

    /// <summary>A map from the author's changes. What is wrong is told, and the keys in use stay as they were.</summary>
    public static (KeyMap? Map, List<string> Problems) From(IReadOnlyDictionary<string, string>? overrides)
    {
        var problems = new List<string>(); var seen = new Dictionary<KeyChord, string>(); var clean = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var command in Commands)
        {
            var text = overrides is not null && overrides.TryGetValue(command.Id, out var own) ? own : command.DefaultKeys;
            if (Parse(text) is not { } chord) { problems.Add($"«{command.Title}»: не понимаю клавишу «{text}»."); continue; }
            if (Reserved.Contains(chord.Key)) { problems.Add($"«{command.Title}»: клавиша {Format(chord)} занята самой картой."); continue; }
            if (seen.TryGetValue(chord, out var other)) { problems.Add($"{Format(chord)}: и «{other}», и «{command.Title}»."); continue; }
            seen[chord] = command.Title;
            if (text != command.DefaultKeys) clean[command.Id] = Format(chord);
        }
        return problems.Count > 0 ? (null, problems) : (new KeyMap(clean), problems);
    }
    public string? Find(int key, bool ctrl, bool shift) => byChord.GetValueOrDefault(new KeyChord(key, ctrl, shift));
    public string Keys(string commandId) => Format(byCommand[commandId]);

    public static KeyChord? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;
        var (ctrl, shift) = (false, false);
        foreach (var part in parts[..^1])
        {
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)) ctrl = true;
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase)) shift = true;
            else return null;
        }
        return Code(parts[^1]) is { } key ? new KeyChord(key, ctrl, shift) : null;
    }
    private static int? Code(string name)
    {
        var upper = name.ToUpperInvariant();
        if (upper.Length == 1 && upper[0] is >= 'A' and <= 'Z' or >= '0' and <= '9') return upper[0];
        if (upper.Length is 2 or 3 && upper[0] == 'F' && int.TryParse(upper[1..], out var f) && f is >= 1 and <= 12) return 0x6F + f;
        return upper switch { "DEL" or "DELETE" => 0x2E, "INS" or "INSERT" => 0x2D, "HOME" => 0x24, "END" => 0x23, "SPACE" => 0x20, "ESC" => 0x1B, "TAB" => 0x09, "ALT" => 0x12, _ => null };
    }
    public static string Format(KeyChord chord)
    {
        var name = chord.Key switch { 0x2E => "Del", 0x2D => "Ins", 0x24 => "Home", 0x23 => "End", 0x20 => "Space", 0x1B => "Esc", 0x09 => "Tab", 0x12 => "Alt", >= 0x70 and <= 0x7B => "F" + (chord.Key - 0x6F), _ => ((char)chord.Key).ToString() };
        return (chord.Ctrl ? "Ctrl+" : "") + (chord.Shift ? "Shift+" : "") + name;
    }
    /// <summary>A panel left on a monitor that is gone comes back to the screen; one still visible stays where the author put it.</summary>
    public static (double Left, double Top) OnScreen(double left, double top, double width, double height, double screenLeft, double screenTop, double screenWidth, double screenHeight)
    {
        var visible = left < screenLeft + screenWidth - 40 && left + width > screenLeft + 40 && top < screenTop + screenHeight - 40 && top + 20 > screenTop;
        return visible ? (left, top) : (screenLeft + 80, screenTop + 80);
    }
}
