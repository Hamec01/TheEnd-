using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>What the corner under the small map says about the one the player has picked, and where it stands.</summary>
public sealed record TargetCard(string Name, string About, string Hint, double Share, string Health, bool Talks)
{
    public readonly record struct Places(double Scale, PlayerHud.Box Panel, PlayerHud.Box Portrait, PlayerHud.Box Bar);

    /// <summary>In the upper right corner; <paramref name="below"/> is the height the small map takes there.</summary>
    public static Places At(double width, double height, double below)
    {
        var s = PlayerHud.For(width, height).Scale; double w = Math.Round(292 * s), left = width - w - 12, top = below + 10;
        PlayerHud.Box Box(double x, double y, double wide, double high) => new(left + Math.Round(x * s), top + Math.Round(y * s), Math.Round(wide * s), Math.Round(high * s));
        return new(s, new(left, top, w, Math.Round(104 * s)), Box(8, 8, 88, 88), Box(106, 34, 176, 18));
    }

    public static TargetCard Of(ActorState actor, CharacterDefinition character, bool armed, NpcSocialState? person = null)
    {
        var beast = Beasts.BeastOf(character.MotionSet) is not null; var enemy = actor.Team == "hostile"; var young = actor.Growth is { } grown && grown < Beasts.Grown;
        var mood = !beast ? enemy ? "враг" : "мирный житель" : actor.Mood switch
        {
            GameWorld.Sleeps => "спит", GameWorld.Eats => "ест", GameWorld.Snarls => "грозит", GameWorld.Howls => "воет", GameWorld.Alert => "насторожен", _ => actor.Moving ? "идёт" : "спокоен"
        };
        if (young) mood = "детёныш, " + mood;
        // Somebody of a village has a name, a trade and something they are at.
        if (person is { CurrentGoal: GameWorld.VillageLife } && !enemy)
            mood = (Trades.Of(person.CurrentRole)?.Call(character.SocialRole == GameWorld.VillageWomanRole).ToLowerInvariant() ?? "без дела") + (actor.Work switch { "plough" => " · пашет", "sow" => " · сеет", "reap" => " · косит", "carry" => " · несёт снопы", "thresh" => " · молотит", "grind" => " · мелет муку", _ => null } ?? person.CurrentActivity switch { "work" => " · за работой", "eat" => " · ест", "socialize" => " · отдыхает с людьми", "sleep" => " · идёт спать", "wander" => " · гуляет", _ => " · отдыхает" });
        return new(person?.Name ?? character.Name, character.Level is { } level ? $"ур. {level} · {mood}" : mood, beast && !enemy ? "" : enemy || beast ? armed ? "" : "Z — достать оружие" : "ПКМ ещё раз — поговорить",
            Math.Clamp(actor.Hp / Math.Max(1, actor.MaxHp), 0, 1), $"{Math.Ceiling(actor.Hp):0} / {actor.MaxHp:0}", !enemy && !beast);
    }
}
