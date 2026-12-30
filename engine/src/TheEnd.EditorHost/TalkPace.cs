using System.Diagnostics;
using TheEnd.Contracts.Foundation;

namespace TheEnd.EditorHost;

/// <summary>
/// A new line of a talk takes no answer for a moment, so a second click meant for the line before does not run over it.
/// The window and the keys ask the same clock.
/// </summary>
public static class TalkPace
{
    private static readonly Stopwatch clock = Stopwatch.StartNew(); private static string shown = ""; private static double since;
    private static double Now => clock.Elapsed.TotalSeconds;
    /// <summary>A short line is let go sooner than a long one. A question that is to be answered quickly does not hold the player.</summary>
    public static double Holds(ActiveDialogueState talk) => talk.AnswerSeconds is not null ? .35 : Math.Clamp(.45 + talk.Text.Length / 110.0, .6, 1.6);
    /// <summary>How full the bar is, 0..1; asked for a line for the first time it begins.</summary>
    public static double Share(ActiveDialogueState talk)
    {
        var key = talk.DialogueId + "|" + talk.NodeId + "|" + talk.Text; if (key != shown) { shown = key; since = Now; }
        return Math.Clamp((Now - since) / Holds(talk), 0, 1);
    }
    public static bool Ready(ActiveDialogueState talk) => Share(talk) >= 1;
    /// <summary>The talk is over: the same words said again are new ones.</summary>
    public static void Over() => shown = "";
}
