using TheEnd.Contracts;

namespace TheEnd.Runtime;

public static class ChibiEquipmentRules
{
    public const int MinSetPieces = 3;
    public const int MaxSetPieces = 6;

    public static bool SupportsSlot(EquipmentSlot slot) => Enum.IsDefined(slot);

    public static IReadOnlyList<EquipmentProblem> ValidateSet(EquipmentSetDefinition definition)
    {
        var problems = new List<EquipmentProblem>();
        void Error(string code, string path, string message) => problems.Add(new(code, path, message));
        if (string.IsNullOrWhiteSpace(definition.Id)) Error("set-id", "id", "Нужен стабильный ID комплекта.");
        if (definition.Pieces is null)
        {
            Error("set-pieces", "pieces", "Нужен список предметов комплекта.");
            return problems;
        }
        if (definition.Pieces.Count is < MinSetPieces or > MaxSetPieces)
            Error("set-size", "pieces", "Комплект чиби должен содержать от 3 до 6 предметов.");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var slots = new HashSet<EquipmentSlot>();
        for (var i = 0; i < definition.Pieces.Count; i++)
        {
            var piece = definition.Pieces[i];
            if (piece is null)
            {
                Error("set-piece", $"pieces[{i}]", "Нужен предмет комплекта.");
                continue;
            }
            if (string.IsNullOrWhiteSpace(piece.ItemId) || !ids.Add(piece.ItemId))
                Error("set-item", $"pieces[{i}].itemId", "Нужен уникальный ID предмета комплекта.");
            if (!SupportsSlot(piece.Slot))
                Error("equipment-slot", $"pieces[{i}].slot", "Этот слот отсутствует в экипировке чиби.");
            else if (!slots.Add(piece.Slot))
                Error("set-slot", $"pieces[{i}].slot", "Предметы комплекта должны надеваться одновременно; слот уже занят.");
        }
        return problems;
    }
}
