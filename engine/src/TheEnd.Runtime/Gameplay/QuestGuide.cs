using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>Where the arrow beside the hero points: the nearest goal of the task the player follows. From a room it leads out first, to somebody in a house it leads to the door.</summary>
public static class QuestGuide
{
    /// <summary>Nearer than this the goal is seen anyway and the arrow is gone.</summary>
    public const double Arrived = 5;
    public readonly record struct Way(double X, double Z, double Metres);

    public static Way? To(ProjectDocument project, GameWorldState world)
    {
        if (world.TrackedQuestId is not { Length: > 0 } quest) return null; var hero = world.Actors[0]; var room = Rooms.Around(project, hero.X, hero.Z); Way? best = null;
        foreach (var mark in world.QuestMarkers)
        {
            if (mark.QuestId != quest || mark.Kind == "quest_offer") continue; var there = Rooms.Around(project, mark.X, mark.Z); Way way;
            if (there?.Id == room?.Id) way = Measure(mark.X, mark.Z, hero);
            else if (room is not null) { var (x, z) = Rooms.Exit(room); way = new(x, z, Math.Max(Arrived, Measure(x, z, hero).Metres)); } // out first, however near the door is
            else if (MiniMap.Outside(project, mark.X, mark.Z) is { } door) way = Measure(door.X, door.Z, hero);
            else continue;
            if (mark.Kind == "objective_area" && way.Metres < mark.Radius) return null; // somewhere here: to be found by oneself
            if (best is null || way.Metres < best.Value.Metres) best = way;
        }
        return best is { Metres: >= Arrived } ? best : null;
    }
    private static Way Measure(double x, double z, ActorState hero) => new(x, z, Math.Sqrt((x - hero.X) * (x - hero.X) + (z - hero.Z) * (z - hero.Z)));
    public static string Far(double metres) => metres >= 1000 ? $"{(metres / 1000).ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"))} км" : $"{Math.Round(metres / 5) * 5:0} м";
}
