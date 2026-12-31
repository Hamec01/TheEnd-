using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The smithy in the world. A person whose role is <see cref="Smith"/> has one: its places stand in a row to the left of where they were put. For a trial one
/// can also be set beside the hero. The work itself is in <see cref="Forging"/>; what it takes and gives, in <see cref="SmithGoods"/>.
/// </summary>
public sealed partial class GameWorld
{
    public const string CheatForge = "forge", ForgeOrder = "forge";
    /// <summary>Orders of the fitting: the three notches after the word, "fit-312"; the colour of a part, "paint-blade-5f84b4", or "x" for as painted; and the sword taken as it is.</summary>
    public const string FitOrder = "fit-", PaintOrder = "paint-", FitDone = "fitted";
    public const string Smith = "smith";
    /// <summary>From the smith to the middle of the smithy, metres; how near the hero comes to find it ready.</summary>
    public const double SmithAside = 6; private const double SmithyNear = 40, SmithyLeft = 6;
    private ForgeState? forge;

    private void PlaceForge()
    {
        TakeFitted(); if (forge is { SmithId: null }) { forge = null; if (Player.Order == ForgeOrder) Player.Order = "none"; Event("info", "Черновая кузница убрана."); return; }
        if (RoomAt(Player.X, Player.Z) is not null || Player.X < 0) { Event("error", "Кузницу ставят на улице."); return; }
        forge = Forging.Vacant(Math.Clamp(Player.X + 2.3, 4, Width - 5), Player.Z, Tick % 1_000_000 + 1); TeachCraft(Crafts.Smith, 0);
        foreach (var (id, quantity) in SmithGoods.Blank) AddItem(id, quantity * 3); Event("info", "Черновая кузница рядом, металла на три клинка. Держите левую кнопку на горне.");
    }
    /// <summary>The smithy the hero comes to is made ready; what lay finished in it is cleared once the hero has gone.</summary>
    private void KeepSmithy()
    {
        if (Tick % 15 != 0 || Player.X < 0) return;
        if (forge is { } f && Distance(Player.X, Player.Z, f.X, f.Z) is var away)
        {
            if (away > SmithyLeft) TakeFitted(); // Who walks off takes the sword as it is.
            if (forge.Stage is Forging.Done or Forging.Scrap && away > SmithyLeft) forge = Forging.Vacant(f.X, f.Z, f.Seed + 1) with { SmithId = f.SmithId, Marks = f.Marks, Parts = Unfitted(f) };
            if (away < SmithyNear) return;
        }
        if (actors.Where(a => a.HomeX >= 0 && a.ArenaRunId is null && characters[a.CharacterId].SocialRole == Smith).MinBy(a => Distance(Player.X, Player.Z, a.HomeX, a.HomeZ)) is { } smith && forge?.SmithId != smith.Id && Distance(Player.X, Player.Z, smith.HomeX, smith.HomeZ) < SmithyNear)
            forge = Forging.Vacant(smith.HomeX - SmithAside, smith.HomeZ, Tick % 1_000_000 + 1) with { SmithId = smith.Id };
    }
    /// <summary>A new blank into the fire, for the hero's own iron and coal.</summary>
    private void LayBlank(ForgeState f)
    {
        if (!Forging.Over(f)) return;
        if (crafts.All(c => c.Id != Crafts.Smith)) { Event("error", "Вы не умеете ковать. Спросите кузнеца, он научит."); return; }
        if (SmithGoods.Blank.Any(b => bag.Where(s => s.ItemId == b.Id).Sum(s => s.Quantity) < b.Quantity)) { Event("error", $"На клинок нужны {SmithGoods.BlankWords}. Их продаёт кузнец."); return; }
        foreach (var (id, quantity) in SmithGoods.Blank) for (var n = 0; n < quantity; n++) RemoveItem(id);
        forge = Forging.Begin(f.X, f.Z, f.Seed + 1) with { Marks = f.Marks, SmithId = f.SmithId, Parts = Unfitted(f) }; RecheckQuests();
    }
    /// <summary>The next sword starts from the same parts, not from the last one's fitting and colours.</summary>
    private static string? Unfitted(ForgeState f) => f.Parts is null ? null : SmithSwords.Plainly(f.Parts);
    private void TakeFitted() { if (forge is { Stage: Forging.Fits } f) Mind(f with { Stage = Forging.Done }); }
    private void WorkForge(PlayerInput input)
    {
        if (forge is not { } f || !Player.Alive || CombatMode) return;
        if (input.Type == "forgeDo")
        {
            if (input.ChoiceId == "again") { LayBlank(f); return; }
            // Which blade, guard and hilt: before the blank is laid in. What lay finished is cleared, it is in the bag already.
            if (input.ChoiceId is "blade" or "guard" or "hilt") { if (Forging.Over(f)) forge = Forging.Vacant(f.X, f.Z, f.Seed) with { SmithId = f.SmithId, Marks = f.Marks, Parts = SmithSwords.Next(f.Parts, input.ChoiceId) }; return; }
            if (f.Stage == Forging.Fits)
            {
                if (input.ChoiceId == FitDone) TakeFitted();
                else if (input.ChoiceId?.StartsWith(FitOrder, StringComparison.Ordinal) == true && SmithSwords.Fit.Read(input.ChoiceId[FitOrder.Length..]) is { } fit) forge = f with { Parts = SmithSwords.Fitted(f.Parts, fit) };
                else if (input.ChoiceId?.Split('-') is ["paint", "blade" or "guard" or "hilt", var colour] words && (colour == "x" || SmithSwords.Paint.Colour(colour))) forge = f with { Parts = SmithSwords.Fitted(f.Parts, SmithSwords.FitOf(f.Parts), SmithSwords.PaintOf(f.Parts).With(words[1], colour == "x" ? null : colour)) };
                return;
            }
            Mind(input.ChoiceId switch
            {
                "fold" when Forging.At(f, Player.X, Player.Z) == Forging.Anvil => Forging.Fold(f), "finish" => Forging.Finish(f), _ => f
            });
            return;
        }
        if (f.Stage == Forging.Fits) return;
        if (input.Type == "forgeAim") { if (input.X is { } to) forge = Aimed(f, to); return; }
        if (input.Held != true) { Mind((f.Dipped ? Forging.Lift(f) : f) with { Held = false }); return; }
        if (input.X is not { } x || input.Z is not { } z || Forging.StationAt(f, x, z) is not { } station) return;
        // A cold smithy: the click at the hearth lays the blank in.
        if (f.Stage == Forging.Empty && station.Id == Forging.Hearth) { LayBlank(f); f = forge; }
        if (Forging.Over(f)) return;
        if (Forging.At(f, Player.X, Player.Z) != station.Id) { Player.Order = ForgeOrder; Player.OrderX = f.X + station.Dx; Player.OrderZ = f.Z; Player.OrderTargetId = null; forge = f with { Held = station.Id == Forging.Hearth }; return; }
        Mind(station.Id switch { Forging.Anvil => Forging.Strike(f, Forging.Along(f, Forging.Anvil, x)), Forging.Barrel => Forging.Dip(f), _ => Aimed(f, x) with { Held = true } });
    }
    private static ForgeState Aimed(ForgeState f, double x) => f with { Aim = Math.Clamp(Forging.Along(f, Forging.Stone, x), 0, .999) };
    private void ForgeOrders(Actor player, double dt)
    {
        if (forge is null || Distance(player.X, player.Z, player.OrderX, player.OrderZ) < .1 || !GoTo(player, player.OrderX, player.OrderZ, dt)) player.Order = "none";
    }
    private void UpdateForge(double dt) { KeepSmithy(); if (forge is { } f) Mind(Forging.Step(f, Forging.At(f, Player.X, Player.Z), dt)); }
    /// <summary>Keeps the new state; a ground blade waits to be fitted, a blade finished or spoilt teaches the trade and goes into the bag as a sword or as scrap.</summary>
    private void Mind(ForgeState now)
    {
        if (forge?.Stage == Forging.Grinds && now.Stage == Forging.Done) now = now with { Stage = Forging.Fits };
        var ended = forge is { } before && !Forging.Over(before) && Forging.Over(now); forge = now; if (!ended) return;
        AddItem(now.Stage == Forging.Done ? SmithGoods.SwordOf(now.Quality, now.Parts) : SmithGoods.Scrap); TeachCraft(Crafts.Smith, Forging.Teaches(now));
    }
}
