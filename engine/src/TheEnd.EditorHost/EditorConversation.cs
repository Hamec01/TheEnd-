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
        var board = dialogue is null && interaction is null && shop is null && offers.Count == 0 && world.BoardId is { } boardId ? Board(world, project, boardId) : null;
        var sig = board is not null ? "b|" + board.Value.Signature : shop is not null ? "s|" + shop.Value.Signature : dialogue is not null
            ? $"d|{target.ActualWidth:0}x{target.ActualHeight:0}|{dialogue.SpeakerId}|{string.Join(",", dialogue.Participants)}|{dialogue.DialogueId}|{dialogue.NodeId}|{dialogue.Text}|{string.Join(",", dialogue.Choices.Select(c => c.Id + (c.Available ? "+" : "-")))}"
            : interaction is not null
                ? $"i|{interaction.InteractionId}|{string.Join(",", interaction.Choices.Select(c => c.Id + (c.Available ? "+" : "-")))}"
                : offers.Count > 0 ? "q|" + string.Join(",", offers.Select(o => o.Id)) : "";
        if (sig == signature && (sig == "" || popup.IsOpen)) return;
        signature = sig; if (dialogue is null) TalkPace.Over();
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
        if (shop is not null) BuildShop(world, project, shop.Value.Seller, shop.Value.Goods); else if (board is not null) BuildBoard(world, project, board.Value.Name, board.Value.Notes); else Build(interaction, offers);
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

    /// <summary>The board the hero reads: its name, its notes, and how far each errand has come, so a taken one changes at once.</summary>
    private static (string Name, List<BoardNote> Notes, string Signature)? Board(GameWorldState world, ProjectDocument project, string id)
    {
        if (project.Placements.FirstOrDefault(p => p.Id == id) is not { } placement) return null;
        var prefab = placement.PrefabId is { } from ? project.Prefabs.FirstOrDefault(p => p.Id == from) : null;
        var notes = TheEnd.Runtime.Foundation.ProjectPresentation.ResolveComponents(placement, prefab).Board?.Notes ?? [];
        return (placement.Name ?? "Доска объявлений", notes, id + "|" + string.Join(",", notes.Select(n => n.Id + StageOf(world, n))));
    }
    private static string? StageOf(GameWorldState world, BoardNote note) => note.QuestId is { Length: > 0 } quest && world.Quests.FirstOrDefault(q => q.QuestId == quest) is { } known ? known.KnownStatus ?? known.Status : null;
    private void BuildBoard(GameWorldState world, ProjectDocument project, string name, List<BoardNote> notes)
    {
        body.Children.Clear(); Title(name);
        if (notes.Count == 0) Words("Пусто. Пока никто ничего не повесил.");
        // Sheets of paper pinned a little askew.
        var sheets = new WrapPanel(); System.Windows.Media.Brush Of(byte r, byte g, byte b) => new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b)); var ink = Of(58, 42, 28);
        foreach (var (note, at) in notes.Select((note, at) => (note, at)))
        {
            var words = new StackPanel();
            words.Children.Add(new TextBlock { Text = "●", Foreground = Of(168, 48, 36), HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12 });
            words.Children.Add(new TextBlock { Text = note.Title, FontWeight = FontWeights.Bold, FontSize = 15, TextWrapping = TextWrapping.Wrap, Foreground = ink, Margin = new Thickness(0, 0, 0, 4) });
            words.Children.Add(new TextBlock { Text = note.Text, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = ink });
            if (note.Author is { Length: > 0 } author) words.Children.Add(new TextBlock { Text = "— " + author, FontSize = 12, FontStyle = FontStyles.Italic, Foreground = ink, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 4, 0, 0) });
            if (note.QuestId is { Length: > 0 } quest && project.Quests.Any(q => q.Id == quest))
            {
                var stage = StageOf(world, note);
                if (stage is null or "available" or "offered") { var take = Ui.Button("Взяться за дело", () => { send(new PlayerInput { Type = "takeNote", QuestId = quest }); returnFocus(); }); take.Margin = new Thickness(0, 8, 0, 0); words.Children.Add(take); }
                else words.Children.Add(new TextBlock { Text = stage is "completed" ? "✓ сделано" : stage is "failed" ? "✕ не вышло" : "✓ вы взялись", FontWeight = FontWeights.SemiBold, Foreground = Of(70, 96, 44), Margin = new Thickness(0, 6, 0, 0) });
            }
            sheets.Children.Add(new Border { Width = 196, Background = at % 2 == 0 ? Of(236, 222, 188) : Of(228, 211, 172), BorderBrush = Of(150, 122, 78), BorderThickness = new Thickness(1), Padding = new Thickness(10, 4, 10, 10), Margin = new Thickness(6, 8, 6, 8), Child = words,
                VerticalAlignment = VerticalAlignment.Top, RenderTransformOrigin = new Point(.5, 0), RenderTransform = new System.Windows.Media.RotateTransform((at % 3 - 1) * 1.4) });
        }
        if (notes.Count > 0) body.Children.Add(new ScrollViewer { Content = sheets, MaxHeight = Math.Max(200, target.ActualHeight * .6), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Answer("Отойти (Esc)", true, null, () => send(new PlayerInput { Type = "closeBoard" }));
    }
    /// <summary>The trader the hero stands at and what is for sale, with what the hero has and wears, so the window follows every purchase.</summary>
    private static (string Seller, List<ItemDefinition> Goods, string Signature)? Shop(GameWorldState world, ProjectDocument project, string shopId)
    {
        if (world.Actors.FirstOrDefault(a => a.Id == shopId) is not { } trader || project.Characters.FirstOrDefault(c => c.Id == trader.CharacterId) is not { } seller) return null;
        if (world.ShopPurse is { } purse) return (world.NpcSocialStates.FirstOrDefault(n => n.NpcId == shopId)?.Name ?? seller.Name, [], $"{shopId}|{purse}|{world.ShopDearth}|{world.Gold}|{string.Join(",", world.ShopOffers.Concat(world.ShopBids).Select(o => o.Id + o.Quantity + ":" + o.Price))}|{string.Join(",", world.BagStacks.Select(s => s.ItemId + s.Quantity + s.StolenFrom))}");
        var goods = seller.ShopItemIds.Select(id => project.Items.FirstOrDefault(i => i.Id == id)).OfType<ItemDefinition>().ToList();
        var worn = string.Join(",", new[] { world.EquippedWeaponId, world.EquippedOffHandId, world.EquippedArmorId, world.EquippedHeadId, world.EquippedHandsId });
        return (seller.Name, goods, $"{shopId}|{world.ShopMarkup}|{string.Join(",", world.BagStacks.Select(s => s.ItemId + s.Quantity + s.StolenFrom))}|{world.Gold}|{string.Join(",", world.Bag)}|{worn}");
    }
    private void BuildShop(GameWorldState world, ProjectDocument project, string seller, List<ItemDefinition> goods)
    {
        body.Children.Clear();
        if (world.ShopPurse is not null) { BuildStall(world, project, seller); return; }
        Title($"⚒ Лавка: {seller}");
        Words($"Золото: {world.Gold}. Купленное можно сразу надеть." + (world.ShopMarkup is > 0 and var more ? $" Вам здесь не доверяют: цены выше на {more}%." : ""));
        var worn = new[] { world.EquippedWeaponId, world.EquippedOffHandId, world.EquippedArmorId, world.EquippedHeadId, world.EquippedHandsId };
        var list = new WrapPanel();
        foreach (var item in goods)
        {
            // What is not worn is bought again and again; arrows by the bundle.
            var id = item.Id; var goesOn = EquipmentSlots.Of(item) is not null; var many = InventoryRules.SoldBy(project, item); var cost = GameWorld.Marked(item.Price * many, world.ShopMarkup); var have = world.Bag.Count(b => b == id); var owned = goesOn && (worn.Contains(id) || have > 0);
            var slot = !goesOn ? have > 0 ? $"в сумке: {have}" : many > 1 ? $"связка: {many} шт." : "в сумку" : item.Slot switch { "offHand" => "левая рука", "head" => "голова", "hands" => "руки", "body" => "тело", _ => item.TwoHanded == true ? "обе руки" : "правая рука" };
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
        // What the hero can sell: everything in the bag that is not for a quest. Stolen things are marked: here somebody may know whose they are.
        var sold = world.BagStacks.Where(s => project.Items.FirstOrDefault(i => i.Id == s.ItemId) is { } i && (i.CanSell ?? i.Kind != "quest")).GroupBy(s => s.ItemId).ToList();
        if (sold.Count > 0)
        {
            Words("Продать по одной штуке:"); var shelf = new WrapPanel();
            foreach (var kind in sold)
            {
                var item = project.Items.First(i => i.Id == kind.Key); var hot = kind.Any(s => s.StolenFrom is not null); var name = $"{item.Name} ×{kind.Sum(s => s.Quantity)}{(hot ? " (краденое)" : "")} — {item.Price} зол.";
                var button = Ui.Button(name, () => { send(new PlayerInput { Type = "sellItem", ItemId = kind.Key }); returnFocus(); }); button.Margin = new Thickness(0, 0, 6, 6); System.Windows.Automation.AutomationProperties.SetName(button, "Продать: " + name); shelf.Children.Add(button);
            }
            body.Children.Add(new ScrollViewer { Content = shelf, MaxHeight = 120, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        }
        Answer("Закрыть лавку (Esc)", true, null, () => send(new PlayerInput { Type = "closeShop" }));
    }

    /// <summary>A stall of the village: so much of everything as there really is, and what this one takes from the hero while there are coins in the purse.</summary>
    private void BuildStall(GameWorldState world, ProjectDocument project, string seller)
    {
        Title($"Торгует {seller}"); Words($"Ваше золото: {world.Gold}. В кошельке у продавца: {world.ShopPurse}." + (world.ShopMarkup is > 0 and var more ? $" Вам здесь не доверяют: цены выше на {more}%." : "") + (world.ShopDearth is > 0 and var dearth ? $" В амбаре пустовато: мука и хлеб дороже на {dearth}%." : ""));
        WrapPanel Shelf(IEnumerable<ShopOffer> offers, bool buys)
        {
            var list = new WrapPanel();
            foreach (var offer in offers)
            {
                if (project.Items.FirstOrDefault(i => i.Id == offer.Id) is not { } item) continue; var able = buys ? world.Gold >= offer.Price : offer.Quantity > 0; var have = world.BagStacks.Where(s => s.ItemId == offer.Id).ToList(); var hot = !buys && have.Any(s => s.StolenFrom is not null);
                var many = buys ? $"есть {offer.Quantity}" : $"у вас {have.Sum(s => s.Quantity)}" + (hot ? ", краденое" : ""); var does = item.Heal is > 0 and var heal ? $" · лечит {heal:0}" : "";
                var button = Ui.Button(item.Name, () => { send(new PlayerInput { Type = buys ? "buyItem" : "sellItem", ItemId = offer.Id, Quantity = buys ? 1 : null }); returnFocus(); });
                var words = new StackPanel { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children =
                {
                    new TextBlock { Text = item.Name, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold }, new TextBlock { Text = many + does, TextWrapping = TextWrapping.Wrap, Foreground = hot ? Ui.Bad : Ui.Muted, FontSize = 11 },
                    new TextBlock { Text = (buys ? "Купить: " : "Продать: ") + offer.Price + " зол.", FontWeight = FontWeights.SemiBold, Foreground = able ? Ui.Accent : Ui.Bad, FontSize = 12 }
                } };
                var card = new DockPanel { Width = 187, HorizontalAlignment = HorizontalAlignment.Left }; var picture = pictures.Of(item, 48, faint: !able); DockPanel.SetDock(picture, Dock.Left); card.Children.Add(picture); card.Children.Add(words); button.Content = card;
                button.IsEnabled = able; button.Width = 205; button.Padding = new Thickness(8, 4, 8, 4); button.HorizontalContentAlignment = HorizontalAlignment.Stretch; button.Margin = new Thickness(0, 0, 6, 6);
                System.Windows.Automation.AutomationProperties.SetName(button, $"{(buys ? "Купить" : "Продать")}: {item.Name}, {many}, {offer.Price} зол."); list.Children.Add(button);
            }
            return list;
        }
        void Show(WrapPanel list, double share) => body.Children.Add(new ScrollViewer { Content = list, MaxHeight = Math.Max(110, target.ActualHeight * share), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        if (world.ShopOffers.Count > 0) Show(Shelf(world.ShopOffers, true), .4); else Words("Всё распродано. Приходите позже.");
        if (world.ShopBids.Count > 0) { Words("Возьмёт у вас:"); Show(Shelf(world.ShopBids, false), .22); }
        Answer("Отойти от прилавка (Esc)", true, null, () => send(new PlayerInput { Type = "closeShop" }));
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

