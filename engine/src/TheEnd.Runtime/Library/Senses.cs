using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// How one kind notices others. Sight: metres ahead within an arc, degrees. Hearing: from how far an ordinary walk is heard, whichever way
/// it looks. Smell: metres all round. All of it in quiet dry daylight.
/// </summary>
public sealed record Senses(double Sight, double Arc, double Hearing, double Smell)
{
    private static readonly Senses Person = new(12, 130, 7, 0), Beast = new(12, 140, 9, 6);
    private static readonly Dictionary<string, Senses> Kinds = new(StringComparer.Ordinal)
    {
        ["wolf"] = new(14, 140, 12, 7), ["hare"] = new(10, 300, 9, 2), ["deer"] = new(14, 280, 12, 6),
        ["boar"] = new(8, 150, 9, 9), ["fox"] = new(12, 150, 12, 6), ["bear"] = new(10, 140, 8, 11),
        ["viper"] = new(5, 200, 5, 3), ["cobra"] = new(6, 200, 5, 3), ["scorpion"] = new(4, 220, 5, 2), ["lizard"] = new(8, 300, 7, 2), ["monitor"] = new(9, 160, 7, 7)
    };
    public static Senses Of(CharacterDefinition character) => Beasts.BeastOf(character.MotionSet) is { } beast ? Kinds.GetValueOrDefault(Beasts.KindOf(beast)) ?? Beast
        : Person with { Sight = Math.Max(character.AggroRadius, 1) };
}
