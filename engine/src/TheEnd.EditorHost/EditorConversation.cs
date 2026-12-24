using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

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
    private readonly ItemPictures pictures;
    private readonly Func<string, System.Windows.Media.ImageSource> faces;
    /// <summary>The box for events, offers and the shop; a talk takes the whole width instead (<see cref="TalkView"/>).</summary>
    private readonly Border box;
    private GameWorldState? last;
    private ProjectDocument? lastProject;
    /// <summary>The same words and answers as before: nothing to rebuild, and the buttons under the mouse stay put.</summary>
    private string signature = "";

    public ConversationOverlay(FrameworkElement target, Action<PlayerInput> send, Action returnFocus, ItemPictures pictures, Func<string, System.Windows.Media.ImageSource> faces)
    {
        this.target = target; this.send = send; this.returnFocus = returnFocus; this.pictures = pictures; this.faces = faces;
        popup.PlacementTarget = target;
        popup.Child = box = new Border
        {
            Background = Ui.Panel, BorderBrush = Ui.Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14, 10, 14, 10), Child = body
        };
        System.Windows.Automation.AutomationProperties.SetName(box, "Разговор");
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
        var shop = dialogue is null && interaction is null && world.ShopNpcId is { } shopId ? Shop(world, project, shopId) : null;
        var sig = shop is not null ? "s|" + shop.Value.Signature : dialogue is not null
            ? $"d|{target.ActualWidth:0}x{target.ActualHeight:0}|{dialogue.SpeakerId}|{string.Join(",", dialogue.Participants)}|{dialogue.DialogueId}|{dialogue.NodeId}|{dialogue.Text}|{string.Join(",", dialogue.Choices.Select(c => c.Id + (c.Available ? "+" : "-")))}"
            : interaction is not null
                ? $"i|{interaction.InteractionId}|{string.Join(",", interaction.Choices.Select(c => c.Id + (c.Available ? "+" : "-")))}"
                : offers.Count > 0 ? "q|" + string.Join(",", offers.Select(o => o.Id)) : "";
        if (sig == signature && (sig == "" || popup.IsOpen)) return;
        signature = sig;
        if (sig == "") { popup.IsOpen = false; return; }
        if (dialogue is not null && shop is null)
        {
            popup.Child = TalkView.Build(dialogue, project, target.ActualWidth, target.ActualHeight, faces,
                id => { send(new PlayerInput { Type = "chooseDialogue", DialogueId = dialogue.DialogueId, ChoiceId = id }); returnFocus(); }, () => { send(new PlayerInput { Type = "closeDialogue" }); returnFocus(); });
            // Kept open from line to line: only the words change.
            popup.HorizontalOffset = 0; popup.VerticalOffset = target.ActualHeight - ((FrameworkElement)popup.Child).Height; popup.IsOpen = true;
            return;
        }
        if (!ReferenceEquals(popup.Child, box)) { popup.IsOpen = false; popup.Child = box; }
        if (shop is not null) BuildShop(world, project, shop.Value.Seller, shop.Value.Goods); else Build(interaction, offers);
        Place();
    }

    /// <summary>The window came back to the front: a popup would otherwise float over other programs while it is away.</summary>
    public void Activated() { if (last is not null && lastProject is not null) { signature = ""; Update(last, lastProject); } }
    public void Hide() { popup.IsOpen = false; }
    public void Reset() { popup.IsOpen = false; signature = ""; last = null; lastProject = null; }

    private void Build(PendingInteractionState? interaction, List<(string Id, string Name, string Text)> offers)
    {
        body.Children.Clear();
        if (interaction is not null)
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

    /// <summary>The trader the hero stands at and what is for sale, with what the hero has and wears, so the window follows every purchase.</summary>
    private static (string Seller, List<ItemDefinition> Goods, string Signature)? Shop(GameWorldState world, ProjectDocument project, string shopId)
    {
        if (world.Actors.FirstOrDefault(a => a.Id == shopId) is not { } trader || project.Characters.FirstOrDefault(c => c.Id == trader.CharacterId) is not { } seller) return null;
        var goods = seller.ShopItemIds.Select(id => project.Items.FirstOrDefault(i => i.Id == id)).OfType<ItemDefinition>().ToList();
        var worn = string.Join(",", new[] { world.EquippedWeaponId, world.EquippedOffHandId, world.EquippedArmorId, world.EquippedHeadId });
        return (seller.Name, goods, $"{shopId}|{world.Gold}|{string.Join(",", world.Bag)}|{worn}");
    }
    private void BuildShop(GameWorldState world, ProjectDocument project, string seller, List<ItemDefinition> goods)
    {
        body.Children.Clear();
        Title($"⚒ Лавка: {seller}");
        Words($"Золото: {world.Gold}. Купленное можно сразу надеть.");
        var worn = new[] { world.EquippedWeaponId, world.EquippedOffHandId, world.EquippedArmorId, world.EquippedHeadId };
        var list = new WrapPanel();
        foreach (var item in goods)
        {
            // What is not worn is bought again and again; arrows by the bundle.
            var id = item.Id; var goesOn = EquipmentSlots.Of(item) is not null; var many = InventoryRules.SoldBy(project, item); var cost = item.Price * many; var have = world.Bag.Count(b => b == id); var owned = goesOn && (worn.Contains(id) || have > 0);
            var slot = !goesOn ? have > 0 ? $"в сумке: {have}" : many > 1 ? $"связка: {many} шт." : "в сумку" : item.Slot switch { "offHand" => "левая рука", "head" => "голова", "body" => "тело", _ => item.TwoHanded == true ? "обе руки" : "правая рука" };
            var traits = item.Attacks.Count > 0 ? "урон " + string.Join("/", item.Attacks.Select(a => a.Damage.ToString("0.#"))) : item.Attack is { } at ? $"урон {at.Damage:0.#}" : item.Armor is > 0 ? $"броня {item.Armor:0.#}" : "";
            var (text, enabled, input) = worn.Contains(id) ? ($"✓ {item.Name} — надето", false, (PlayerInput?)null)
                : owned ? ($"Надеть: {item.Name}", true, new PlayerInput { Type = "equip", ItemId = id })
                : ($"{item.Name}{(many > 1 ? $" ×{many}" : "")} — {cost} зол.", world.Gold >= cost, new PlayerInput { Type = "buyItem", ItemId = id, Quantity = many });
            var button = Ui.Button(text, () => { if (input is not null) send(input); returnFocus(); });
            // The thing itself on the left; beside it its name, what it is, and the price or what can be done with it. Long names wrap instead of being cut.
            var words = new StackPanel { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children =
            {
                new TextBlock { Text = many > 1 ? $"{item.Name} ×{many}" : item.Name, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold },
                new TextBlock { Text = traits.Length > 0 ? $"{slot} · {traits}" : slot, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Muted, FontSize = 11 },
                new TextBlock { Text = worn.Contains(id) ? "✓ надето" : owned ? "Надеть" : $"{cost} зол.", FontWeight = FontWeights.SemiBold, Foreground = owned || enabled ? Ui.Accent : Ui.Bad, FontSize = 12 }
            } };
            var card = new DockPanel { Width = 187, HorizontalAlignment = HorizontalAlignment.Left };
            var picture = pictures.Of(item, 60, faint: !owned && !enabled); DockPanel.SetDock(picture, Dock.Left); card.Children.Add(picture); card.Children.Add(words);
            button.Content = card;
            button.IsEnabled = enabled; button.Width = 205; button.Padding = new Thickness(8, 4, 8, 4); button.HorizontalContentAlignment = HorizontalAlignment.Stretch; button.Margin = new Thickness(0, 0, 6, 6); button.VerticalContentAlignment = VerticalAlignment.Top;
            System.Windows.Automation.AutomationProperties.SetName(button, text);
            list.Children.Add(button);
        }
        body.Children.Add(new ScrollViewer { Content = list, MaxHeight = Math.Max(200, target.ActualHeight * .6), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Answer("Закрыть лавку (Esc)", true, null, () => send(new PlayerInput { Type = "closeShop" }));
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
        var border = box;
        border.Width = Math.Clamp(target.ActualWidth - 40, 260, 680);
        popup.IsOpen = false;
        border.Measure(new Size(border.Width, double.PositiveInfinity));
        popup.HorizontalOffset = Math.Max(0, (target.ActualWidth - border.Width) / 2);
        popup.VerticalOffset = Math.Max(0, target.ActualHeight - border.DesiredSize.Height - 16);
        popup.IsOpen = true;
    }
}

