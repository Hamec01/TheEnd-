using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using TheEnd.Contracts.Foundation;

namespace TheEnd.EditorHost;

/// <summary>
/// What the player must answer while the game fills the window: an NPC speaking, a scripted event, a quest offer.
/// A popup, because nothing drawn by WPF can lie over the map's own window. It does not depend on the game panel (Tab).
/// </summary>
public sealed class ConversationOverlay
{
    private readonly Popup popup = new() { Placement = PlacementMode.Relative, AllowsTransparency = true, StaysOpen = true };
    private readonly StackPanel body = new();
    private readonly FrameworkElement target;
    private readonly Action<PlayerInput> send;
    private readonly Action returnFocus;
    private GameWorldState? last;
    private ProjectDocument? lastProject;
    /// <summary>The same words and answers as before: nothing to rebuild, and the buttons under the mouse stay put.</summary>
    private string signature = "";

    public ConversationOverlay(FrameworkElement target, Action<PlayerInput> send, Action returnFocus)
    {
        this.target = target; this.send = send; this.returnFocus = returnFocus;
        popup.PlacementTarget = target;
        popup.Child = new Border
        {
            Background = Ui.Panel, BorderBrush = Ui.Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14, 10, 14, 10), Child = body
        };
        System.Windows.Automation.AutomationProperties.SetName(popup.Child, "Разговор");
    }

    public bool IsOpen => popup.IsOpen;

    /// <summary>Quests the hero was offered and has not yet answered, as the hero knows them.</summary>
    public static IEnumerable<(string Id, string Name, string Text)> Offers(GameWorldState world, ProjectDocument project) =>
        world.Quests.Where(q => q.IsHidden != true && (q.KnownStatus ?? q.Status) == "offered")
            .Select(q =>
            {
                var def = project.Quests.Concat(world.DynamicQuests.Select(d => d.Quest)).FirstOrDefault(x => x.Id == q.QuestId);
                return (q.QuestId, q.TitleOverride ?? def?.Name ?? q.QuestId, def?.OfferText ?? "");
            });

    /// <summary>Called for every new state of the game; rebuilds only when what is shown has changed.</summary>
    public void Update(GameWorldState world, ProjectDocument project)
    {
        last = world; lastProject = project;
        var dialogue = world.ActiveDialogue; var interaction = world.ActiveInteraction; var offers = Offers(world, project).ToList();
        var sig = dialogue is not null
            ? $"d|{dialogue.DialogueId}|{dialogue.NodeId}|{dialogue.Text}|{string.Join(",", dialogue.Choices.Select(c => c.Id + (c.Available ? "+" : "-")))}"
            : interaction is not null
                ? $"i|{interaction.InteractionId}|{string.Join(",", interaction.Choices.Select(c => c.Id + (c.Available ? "+" : "-")))}"
                : offers.Count > 0 ? "q|" + string.Join(",", offers.Select(o => o.Id)) : "";
        if (sig == signature && (sig == "" || popup.IsOpen)) return;
        signature = sig;
        if (sig == "") { popup.IsOpen = false; return; }
        Build(dialogue, interaction, offers);
        Place();
    }

    /// <summary>The window came back to the front: a popup would otherwise float over other programs while it is away.</summary>
    public void Activated() { if (last is not null && lastProject is not null) { signature = ""; Update(last, lastProject); } }
    public void Hide() { popup.IsOpen = false; }
    public void Reset() { popup.IsOpen = false; signature = ""; last = null; lastProject = null; }

    private void Build(ActiveDialogueState? dialogue, PendingInteractionState? interaction, List<(string Id, string Name, string Text)> offers)
    {
        body.Children.Clear();
        if (dialogue is not null)
        {
            Title($"💬 {dialogue.SpeakerName}");
            Words(dialogue.Text);
            var n = 0;
            foreach (var c in dialogue.Choices)
            {
                var id = c.Id;
                n++;
                Answer($"{n}. {c.Text}", c.Available, c.LockedReason, () => send(new PlayerInput { Type = "chooseDialogue", DialogueId = dialogue.DialogueId, ChoiceId = id }));
            }
            Answer("Завершить разговор (Esc)", true, null, () => send(new PlayerInput { Type = "closeDialogue" }));
        }
        else if (interaction is not null)
        {
            Title($"✦ {interaction.Title}");
            Words(interaction.Description);
            var n = 0;
            foreach (var c in interaction.Choices)
            {
                var id = c.Id;
                n++;
                Answer($"{n}. {c.Text}", c.Available, c.LockedReason, () => send(new PlayerInput { Type = "chooseInteraction", InteractionId = interaction.InteractionId, ChoiceId = id }));
            }
            Answer("Закрыть (Esc)", true, null, () => send(new PlayerInput { Type = "closeInteraction" }));
        }
        else
        {
            foreach (var offer in offers)
            {
                var id = offer.Id;
                Title($"❗ Предложено задание: {offer.Name}");
                if (offer.Text.Length > 0) Words($"«{offer.Text}»");
                Answer("✓ Принять", true, null, () => send(new PlayerInput { Type = "acceptQuest", QuestId = id }));
                Answer("✕ Отклонить", true, null, () => send(new PlayerInput { Type = "declineQuest", QuestId = id }));
            }
        }
    }

    private void Title(string text) => body.Children.Add(new TextBlock { Text = text, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Ui.Accent, Margin = new Thickness(0, 0, 0, 4) });
    private void Words(string text) => body.Children.Add(new TextBlock { Text = text, FontSize = 14, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Text, Margin = new Thickness(0, 0, 0, 8) });
    private void Answer(string text, bool available, string? reason, Action act)
    {
        var shown = available ? text : $"🔒 {text} — {reason ?? "сейчас недоступно"}";
        var button = Ui.Button(shown, () => { act(); returnFocus(); });
        button.IsEnabled = available;
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        System.Windows.Automation.AutomationProperties.SetName(button, shown);
        body.Children.Add(button);
    }

    /// <summary>Bottom centre of the map, as wide as a line of text reads well.</summary>
    private void Place()
    {
        var border = (Border)popup.Child;
        border.Width = Math.Clamp(target.ActualWidth - 40, 260, 680);
        popup.IsOpen = false;
        border.Measure(new Size(border.Width, double.PositiveInfinity));
        popup.HorizontalOffset = Math.Max(0, (target.ActualWidth - border.Width) / 2);
        popup.VerticalOffset = Math.Max(0, target.ActualHeight - border.DesiredSize.Height - 16);
        popup.IsOpen = true;
    }
}

