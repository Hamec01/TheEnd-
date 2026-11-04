using TheEnd.Runtime.Foundation;

/// <summary>P1-006: the shortcut table says about conflicts, and a panel never gets lost on a monitor that is gone.</summary>
static class KeyMapChecks
{
    public static void Run(Action<bool, string> check)
    {
        check(KeyMap.From(null) is { Map: not null, Problems.Count: 0 }, "keys: the default table has no conflicts");
        var map = KeyMap.Default;
        check(map.Find('W', false, false) == "gizmo.move" && map.Find('Z', true, false) == "edit.undo" && map.Find('Z', true, true) == "edit.redo2" && map.Find('Z', false, false) == "mode.zones" && map.Find(0x74, false, true) == "play.stop", "keys: one letter with different modifiers is different commands");
        check(map.Find('J', false, false) is null, "keys: a free key does nothing");
        check(KeyMap.Parse("ctrl+shift+g") == new KeyChord('G', true, true) && KeyMap.Parse("F12") == new KeyChord(0x7B, false, false) && KeyMap.Parse("Del") == new KeyChord(0x2E, false, false), "keys: text becomes a key");
        check(KeyMap.Parse("") is null && KeyMap.Parse("Ctrl+") is null && KeyMap.Parse("Super+A") is null && KeyMap.Parse("F13") is null && KeyMap.Parse("Ё") is null, "keys: what is not a key is not taken for one");
        foreach (var command in KeyMap.Commands) check(KeyMap.Format(KeyMap.Parse(command.DefaultKeys)!.Value) == command.DefaultKeys, "keys: written back the same: " + command.DefaultKeys);

        var (changed, none) = KeyMap.From(new Dictionary<string, string> { ["edit.duplicate"] = "Ctrl+J" });
        check(changed is not null && none.Count == 0 && changed.Find('J', true, false) == "edit.duplicate" && changed.Find('D', true, false) is null && changed.Keys("edit.duplicate") == "Ctrl+J", "keys: a change takes the old key away");
        check(changed!.Overrides.Count == 1 && changed.Overrides["edit.duplicate"] == "Ctrl+J", "keys: only what differs is kept");
        var (clash, problems) = KeyMap.From(new Dictionary<string, string> { ["edit.duplicate"] = "W" });
        check(clash is null && problems.Single().Contains("W") && problems[0].Contains("Двигать") && problems[0].Contains("Дублировать"), "keys: a conflict is named: " + problems[0]);
        check(KeyMap.From(new Dictionary<string, string> { ["edit.duplicate"] = "Esc" }).Problems.Single().Contains("занята"), "keys: what the map uses itself cannot be taken");
        check(KeyMap.From(new Dictionary<string, string> { ["edit.duplicate"] = "Space" }).Map is null && KeyMap.From(new Dictionary<string, string> { ["edit.delete"] = "что-то" }).Problems.Single().Contains("не понимаю"), "keys: nonsense is refused in words");
        var (swap, swapProblems) = KeyMap.From(new Dictionary<string, string> { ["gizmo.move"] = "E", ["gizmo.rotate"] = "W" });
        check(swap is not null && swapProblems.Count == 0 && swap.Find('E', false, false) == "gizmo.move", "keys: two commands can trade keys");
        check(KeyMap.From(new Dictionary<string, string> { ["no.such.command"] = "J" }).Map is not null, "keys: a command from another version is ignored");

        check(KeyMap.OnScreen(100, 100, 400, 300, 0, 0, 1920, 1080) == (100, 100), "panels: one on the screen stays");
        check(KeyMap.OnScreen(3000, 100, 400, 300, 0, 0, 1920, 1080) == (80, 80), "panels: one on a monitor that is gone comes back");
        check(KeyMap.OnScreen(-3000, 100, 400, 300, 0, 0, 1920, 1080) == (80, 80) && KeyMap.OnScreen(100, 5000, 400, 300, 0, 0, 1920, 1080) == (80, 80), "panels: from any side");
        check(KeyMap.OnScreen(-200, 100, 400, 300, 0, 0, 1920, 1080) == (-200, 100), "panels: partly outside but still reachable stays");
        check(KeyMap.OnScreen(100, -100, 400, 300, 0, 0, 1920, 1080) == (80, 80), "panels: a title bar above the screen could not be grabbed, so it comes back");
        check(KeyMap.OnScreen(-1500, 100, 400, 300, -1920, 0, 3840, 1080) == (-1500, 100), "panels: a second monitor on the left is still a screen");
    }
}
