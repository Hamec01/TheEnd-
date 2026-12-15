using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

namespace TheEnd.Runtime.Library;

public sealed record WorldLawPlan(List<EditOperation> Operations, int Resized, int Colliders, List<string> Unknown, int Grounded = 0);

/// <summary>
/// Brings an existing world under <see cref="WorldLaw"/>: lawful size for every placement whose art is a
/// known Composer pack asset (positions kept) and a footprint collider on its prefab or instance.
/// Produces ordinary editor operations, so the whole change is one Undo step.
/// </summary>
public static class WorldLawCommand
{
    /// <summary>
    /// A tile of a surface pack is ground whatever layer it was saved with, so a world made before this rule draws right without being changed.
    /// </summary>
    public static DrawList LayGround(DrawList list, ProjectDocument project, ComposerPackLibrary library)
    {
        var surfaces = library.Index().Entries.Where(e => e.Category == "surface").Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        if (surfaces.Count == 0) return list;
        var imported = project.ComposerImports.Where(i => surfaces.Contains(i.SourceAssetId)).Select(i => i.AtlasAssetId).ToHashSet(StringComparer.Ordinal);
        var ground = project.Placements.Where(p => p.Kind is not ("npc" or "spawn") && (imported.Contains(p.AssetId)
            || p.PrefabId is { } id && id.StartsWith("prefab-lib-", StringComparison.Ordinal) && surfaces.Contains(id["prefab-lib-".Length..]))).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        return list with { Sprites = list.Sprites.Select(s => ground.Contains(s.Id) ? s with { Layer = WorldLaw.GroundLayer } : s)
            .OrderBy(s => s.Layer).ThenBy(s => s.Z).ThenBy(s => s.Id, StringComparer.Ordinal).ToList() };
    }

    public static WorldLawPlan Plan(ProjectDocument project, ComposerPackLibrary library)
    {
        var entries = library.Index().Entries.ToDictionary(e => e.Id, e => ChibiScale.Sized(e, project), StringComparer.Ordinal);
        LibraryEntry? EntryFor(WorldPlacement placement, PrefabComponents components)
        {
            var assetId = components.Graphics?.AssetId ?? placement.AssetId;
            if (project.ComposerImports.FirstOrDefault(i => i.AtlasAssetId == assetId) is { } import && entries.TryGetValue(import.SourceAssetId, out var fromImport)) return fromImport;
            if (placement.PrefabId is { } prefabId && prefabId.StartsWith("prefab-lib-", StringComparison.Ordinal) && entries.TryGetValue(prefabId["prefab-lib-".Length..], out var fromLibrary)) return fromLibrary;
            return null;
        }
        var operations = new List<EditOperation>(); var unknown = new SortedSet<string>(); var resized = 0; var colliders = 0; var grounded = 0;
        var prefabPhysics = new Dictionary<string, PhysicsComponent?>(StringComparer.Ordinal);
        foreach (var placement in project.Placements)
        {
            if (placement.Kind is "npc" or "spawn") continue;
            var prefab = placement.PrefabId is null ? null : project.Prefabs.FirstOrDefault(p => p.Id == placement.PrefabId);
            var components = ProjectPresentation.ResolveComponents(placement, prefab);
            // Gameplay markers (arena rings) and surfaces keep their authored size.
            if (components.Links?.DefinitionId is { Length: > 0 }) continue;
            if (EntryFor(placement, components) is not { } entry) { unknown.Add(placement.Name ?? placement.Id); continue; }
            if (entry.Category == "surface" && placement.Layer is null or >= 0)
            {
                operations.Add(Op("object.transform") with { Placement = placement with { Layer = WorldLaw.GroundLayer } }); grounded++;
                continue;
            }
            if (entry.Category is "surface" or "vfx" or "character") continue;
            var width = entry.WorldWidth; var height = entry.Height ?? width * entry.Aspect;
            var lawful = placement with { Width = width, Height = height };
            var footprint = ComposerPackLibrary.FootprintFor(entry, width);
            if (prefab is not null && placement.Overrides?.Physics is null)
            {
                // Shared prefab: one lawful collider for all its instances (they all get the lawful size).
                if (!prefabPhysics.ContainsKey(prefab.Id) && prefab.Components.Physics is null && footprint is not null)
                {
                    prefabPhysics[prefab.Id] = footprint; colliders++;
                    operations.Add(Op("prefab.upsert") with { Prefab = prefab with { Components = prefab.Components with { Physics = footprint } } });
                }
            }
            else if (prefab is null && components.Physics is null && footprint is not null)
            {
                lawful = lawful with { Overrides = (placement.Overrides ?? new PlacementOverrides()) with { Physics = footprint } }; colliders++;
            }
            if (Math.Abs(placement.Width - width) > .001 || Math.Abs(placement.Height - height) > .001 || !ReferenceEquals(lawful.Overrides, placement.Overrides))
            {
                if (Math.Abs(placement.Width - width) > .001 || Math.Abs(placement.Height - height) > .001) resized++;
                operations.Add(Op("object.transform") with { Placement = lawful });
            }
        }
        return new(operations, resized, colliders, [.. unknown], grounded);
    }
    private static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };
}
