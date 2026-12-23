using TheEnd.Contracts.Foundation;

/// <summary>Every thing in the game is made of something: what the things of the checks are made of.</summary>
static class Made
{
    public static readonly ItemDefinition Iron = new() { Id = "iron", Name = "Железо", Kind = "material", Price = 0, MassGrams = 500 };
    public static readonly ItemComposition OfIron = new() { Parts = [new() { Part = "вся вещь", MaterialId = "iron", Quantity = 1 }] };
}
