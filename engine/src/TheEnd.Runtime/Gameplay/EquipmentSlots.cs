using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Where the hero wears things: right hand, left hand, body, head, and gloves on the hands. There is nothing for the legs: a chibi has none. An item names its slot; an older item without one goes by its kind:
/// a weapon to the right hand, armour on the body.
/// </summary>
public static class EquipmentSlots
{
    public const string MainHand = "mainHand", OffHand = "offHand", Body = "body", Head = "head", Hands = "hands";
    public static readonly IReadOnlyList<string> All = [MainHand, OffHand, Body, Head, Hands];
    public static string Name(string slot) => slot switch { MainHand => "Правая рука", OffHand => "Левая рука", Body => "Тело", Head => "Голова", Hands => "Руки", _ => slot };

    public static string? Of(ItemDefinition item) => item.Slot is { } slot && All.Contains(slot) ? slot : item.Kind switch { "weapon" => MainHand, "armor" => Body, _ => null };
}
