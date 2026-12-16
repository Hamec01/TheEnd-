using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// Heights measured in chibi: a door is a little taller than a chibi, a tree is taller than a one-storey house.
/// The table lives in the project (numbers the author can change). An asset's height comes, in this order, from
/// its own number, from its door (the top of the door marked on the picture: the house grows until that door is
/// <see cref="DoorId"/> chibi tall), from the class the author gave it, or from its default class (trees, bushes).
/// Everything else keeps <see cref="WorldLaw"/>: buildings keep the proportions the artist drew in Composer.
/// </summary>
public static class ChibiScale
{
    public const string DoorId = "door", House = "house", House2 = "house2", Hall = "hall", Tree = "tree", Bush = "bush";

    /// <summary>
    /// Measured on the village packs: a door takes 12–48 % of a house picture, about a fifth on most, so a one-storey house
    /// with its roof is about six chibi. The door row is not a class of assets: it is the height every marked door gets.
    /// </summary>
    public static readonly IReadOnlyList<ScaleClass> Defaults =
    [
        new() { Id = DoorId, Name = "Дверь", Chibi = 1.2 },
        new() { Id = House, Name = "Дом в 1 этаж", Chibi = 6.0 },
        new() { Id = House2, Name = "Дом в 2 этажа", Chibi = 7.5 },
        new() { Id = Hall, Name = "Большое здание", Chibi = 8.5 },
        new() { Id = Tree, Name = "Дерево", Chibi = 7.0 },
        new() { Id = Bush, Name = "Куст", Chibi = .65 },
    ];
    /// <summary>Height of a door in chibi in this project.</summary>
    public static double Door(ProjectDocument? project) => Classes(project).First(c => c.Id == DoorId).Chibi;
    /// <summary>Classes an asset can be given (the door row is a measure, not a class).</summary>
    public static IReadOnlyList<ScaleClass> Assignable(ProjectDocument? project) => [.. Classes(project).Where(c => c.Id != DoorId)];

    /// <summary>The project's table over the defaults: a class the project names wins, the rest stay.</summary>
    public static IReadOnlyList<ScaleClass> Classes(ProjectDocument? project)
    {
        var own = project?.WorldScale?.Classes ?? [];
        return [.. Defaults.Select(d => own.FirstOrDefault(c => c.Id == d.Id) ?? d), .. own.Where(c => Defaults.All(d => d.Id != c.Id))];
    }

    public static double Metres(double chibi) => chibi * WorldLaw.ChibiHeight;

    /// <summary>
    /// Class of an asset when the author did not choose one: trees and bushes. Buildings keep the height the artist drew
    /// (their doors already stand a little above a chibi) until the author marks a door or picks a class.
    /// </summary>
    public static string? DefaultClass(LibraryEntry entry) => (entry.Category, entry.Group) switch
    {
        ("surface" or "vfx" or "character", _) => null,
        (_, "trees") => Tree,
        (_, "bushes") => Bush,
        _ => null
    };

    /// <summary>Class the asset has in this project: the author's choice, otherwise the default. Null: the world law decides.</summary>
    public static string? ClassOf(LibraryEntry entry, ProjectDocument? project)
    {
        var own = project?.WorldScale?.Assignments.FirstOrDefault(a => a.LibraryId == entry.Id);
        if (own is not null) return string.IsNullOrEmpty(own.ClassId) ? null : own.ClassId;
        return DefaultClass(entry);
    }

    /// <summary>Height in chibi the asset gets in this project, or null when it keeps the world law.</summary>
    public static double? ChibiOf(LibraryEntry entry, ProjectDocument? project)
    {
        var assignment = project?.WorldScale?.Assignments.FirstOrDefault(a => a.LibraryId == entry.Id);
        if (assignment is { Chibi: { } own }) return own;
        if (assignment is { Door: { } door }) return Door(project) / door;
        return ClassOf(entry, project) is { } id && Classes(project).FirstOrDefault(c => c.Id == id) is { } found ? found.Chibi : null;
    }

    /// <summary>The library entry at the size this project gives it: height from the table, width from the picture, collider from the width.</summary>
    public static LibraryEntry Sized(LibraryEntry entry, ProjectDocument? project)
    {
        if (ChibiOf(entry, project) is not { } chibi) return entry;
        var height = Metres(chibi); var width = height / entry.Aspect;
        var footprint = ComposerPackLibrary.FootprintFor(entry, width);
        return entry with { WorldWidth = width, Height = height, CollisionRadius = footprint?.Radius ?? 0 };
    }

    /// <summary>What breaks the rules of proportion, in words for the author. Empty: the table is sound.</summary>
    public static List<string> Problems(ProjectDocument? project)
    {
        var classes = Classes(project).ToDictionary(c => c.Id, StringComparer.Ordinal);
        double Of(string id) => classes[id].Chibi;
        var problems = new List<string>();
        if (Of(DoorId) <= 1) problems.Add($"«{classes[DoorId].Name}» не выше чиби: чиби должен проходить в дверь.");
        if (Of(House) < Of(DoorId) * 1.6) problems.Add($"«{classes[House].Name}» ниже {Of(DoorId) * 1.6:0.0} чиби: дверь ({Of(DoorId):0.0} чиби) в него не влезет.");
        if (Of(Tree) <= Of(House)) problems.Add($"«{classes[Tree].Name}» ({Of(Tree):0.0#}) должно быть выше, чем «{classes[House].Name}» ({Of(House):0.0#}).");
        if (Of(Tree) < WorldLaw.TreePlayers) problems.Add($"«{classes[Tree].Name}» ниже {WorldLaw.TreePlayers:0} чиби: дерево должно быть хотя бы вдвое выше игрока.");
        if (Of(House2) <= Of(House)) problems.Add($"«{classes[House2].Name}» должен быть выше, чем «{classes[House].Name}».");
        if (Of(Hall) < Of(House2)) problems.Add($"«{classes[Hall].Name}» ниже, чем «{classes[House2].Name}».");
        if (Of(Bush) >= Of(House)) problems.Add($"«{classes[Bush].Name}» не ниже дома.");
        return problems;
    }

    /// <summary>
    /// Command <c>scale.set</c>: the table and the per-asset choices. A class must stay in the table while an asset uses it;
    /// ids and numbers are checked here, the rules of proportion are advice (<see cref="Problems"/>), not a refusal.
    /// </summary>
    public static ProjectDocument Set(ProjectDocument project, WorldScale scale)
    {
        var ids = scale.Classes.Select(c => c.Id).ToList();
        if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Count) throw new InvalidDataException("Классы роста повторяются.");
        if (scale.Classes.Any(c => string.IsNullOrWhiteSpace(c.Name))) throw new InvalidDataException("У класса роста нет названия.");
        var known = Classes(project with { WorldScale = scale }).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        var assigned = scale.Assignments.Select(a => a.LibraryId).ToList();
        if (assigned.Distinct(StringComparer.Ordinal).Count() != assigned.Count) throw new InvalidDataException("Один ассет назначен дважды.");
        if (scale.Assignments.FirstOrDefault(a => !string.IsNullOrEmpty(a.ClassId) && (!known.Contains(a.ClassId) || a.ClassId == DoorId)) is { } lost)
            throw new InvalidDataException($"Класса роста «{lost.ClassId}» нет в таблице.");
        return project with { WorldScale = scale };
    }

    /// <summary>
    /// The project's scale with one asset's choice changed: class id (empty: keep the world law, null: back to default),
    /// an optional own number, and the door mark (top of the door as a share of the picture's height; null: not marked).
    /// </summary>
    public static WorldScale Assign(ProjectDocument project, string libraryId, string? classId, double? chibi, double? door = null)
    {
        var scale = project.WorldScale ?? new WorldScale { Classes = [], Assignments = [] };
        var rest = scale.Assignments.Where(a => a.LibraryId != libraryId).ToList();
        if (classId is null && chibi is null && door is null) return scale with { Assignments = rest };
        return scale with { Assignments = [.. rest, new ScaleAssignment { LibraryId = libraryId, ClassId = classId, Chibi = chibi, Door = door }] };
    }
    /// <summary>The asset's door mark in this project (share of the picture's height), or null.</summary>
    public static double? DoorOf(LibraryEntry entry, ProjectDocument? project) => project?.WorldScale?.Assignments.FirstOrDefault(a => a.LibraryId == entry.Id)?.Door;

    /// <summary>The project's scale with one class's number changed.</summary>
    public static WorldScale WithClass(ProjectDocument project, string classId, double chibi)
    {
        var scale = project.WorldScale ?? new WorldScale { Classes = [], Assignments = [] };
        var current = Classes(project).FirstOrDefault(c => c.Id == classId) ?? throw new InvalidDataException("Класс роста не найден.");
        return scale with { Classes = [.. scale.Classes.Where(c => c.Id != classId), current with { Chibi = chibi }] };
    }
}
