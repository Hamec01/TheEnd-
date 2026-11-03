namespace TheEnd.Contracts;

// Gameplay slots are independent of sprite attachment points and hit geometry.
public enum EquipmentSlot { Helmet, Body, Weapon, Shield, Ring1, Ring2, Ring3, Amulet }

public sealed record EquipmentSetPiece(string ItemId, EquipmentSlot Slot);

public sealed class EquipmentSetDefinition
{
    public required string Id { get; init; }
    public required IReadOnlyList<EquipmentSetPiece> Pieces { get; init; }
}

public sealed record EquipmentProblem(string Code, string Path, string Message);
