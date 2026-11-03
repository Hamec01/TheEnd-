using TheEnd.Contracts;
using TheEnd.Runtime;

static class EquipmentChecks
{
    public static void Run(Action<bool, string> check)
    {
        EquipmentSetDefinition Set(params EquipmentSetPiece[] pieces) => new() { Id = "chibi-set", Pieces = pieces };
        var three = new[] { new EquipmentSetPiece("coat", EquipmentSlot.Body), new("sword", EquipmentSlot.Weapon), new("ring", EquipmentSlot.Ring1) };
        var six = three.Concat(new EquipmentSetPiece[] { new("hat", EquipmentSlot.Helmet), new("shield", EquipmentSlot.Shield), new("amulet", EquipmentSlot.Amulet) }).ToArray();
        check(ChibiEquipmentRules.ValidateSet(Set(three)).Count == 0, "three-piece mixed chibi set accepted");
        check(ChibiEquipmentRules.ValidateSet(Set(six)).Count == 0, "six-piece armor weapon shield jewelry set accepted");
        check(ChibiEquipmentRules.ValidateSet(Set(three[..2])).Any(p => p.Code == "set-size"), "two-piece set rejected");
        check(ChibiEquipmentRules.ValidateSet(Set(six.Append(new("ring-two", EquipmentSlot.Ring2)).ToArray())).Any(p => p.Code == "set-size"), "seven-piece set rejected without removing ring slot");
        check(ChibiEquipmentRules.ValidateSet(Set(three[0], three[0], three[2])).Any(p => p.Code == "set-item"), "duplicate item cannot inflate set size");
        check(ChibiEquipmentRules.ValidateSet(Set(three[0], new("robe", EquipmentSlot.Body), three[2])).Any(p => p.Code == "set-slot"), "two body garments cannot occupy one set");
        check(ChibiEquipmentRules.ValidateSet(Set(three[0], three[1], new("boots", (EquipmentSlot)999))).Any(p => p.Code == "equipment-slot"), "unknown legacy slot rejected");
        check(ChibiEquipmentRules.ValidateSet(Set(three[0], three[1], null!)).Any(p => p.Code == "set-piece"), "null set entry diagnosed");
        check(ChibiEquipmentRules.ValidateSet(new() { Id = "", Pieces = null! }).Count == 2, "missing set data diagnosed");
        check(Enum.GetNames<EquipmentSlot>().ToHashSet().SetEquals(new[] { "Helmet", "Body", "Weapon", "Shield", "Ring1", "Ring2", "Ring3", "Amulet" }), "chibi profile has no boots gloves legs belt or outerwear slots");
    }
}
