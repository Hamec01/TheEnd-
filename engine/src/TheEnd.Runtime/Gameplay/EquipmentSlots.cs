using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Where the hero wears things: right hand, left hand, body, head. An item names its slot; an older item without one goes by its kind:
/// a weapon to the right hand, armour on the body.
/// </summary>
public static class EquipmentSlots
{
    public const string MainHand = "mainHand", OffHand = "offHand", Body = "body", Head = "head";
    public static readonly IReadOnlyList<string> All = [MainHand, OffHand, Body, Head];
    public static string Name(string slot) => slot switch { MainHand => "Правая рука", OffHand => "Левая рука", Body => "Тело", Head => "Голова", _ => slot };

    public static string? Of(ItemDefinition item) => item.Slot is { } slot && All.Contains(slot) ? slot : item.Kind switch { "weapon" => MainHand, "armor" => Body, _ => null };
}
