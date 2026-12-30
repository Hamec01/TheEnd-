using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Foundation;

/// <summary>Presentation adapter. Preview actors exercise rendering, never become game NPCs.</summary>
public static class ProjectPresentation
{
    public static DrawList Build(ProjectDocument project, int previewActors)
    {
        ProjectRepository.Validate(project);
        return BuildValidated(project, previewActors);
    }
    internal static DrawList BuildValidated(ProjectDocument project, int previewActors)
    {
        if (previewActors is not (0 or 250)) throw new InvalidDataException("Предпросмотр поддерживает 0 или 250 тестовых спрайтов.");
        var space = project.Spaces[0];
        var textures = new List<DrawTexture>();
        var sprites = new List<DrawSprite>();
        var resolvedPlacements = new List<ResolvedPlacement>();
        if (space.ReferenceAssetId is { } id)
        {
            textures.Add(new() { Id = id, Columns = 1, CellPixels = 2048, Sources = [$"/api/foundation/projects/{project.Id}/reference?revision={project.Revision}"] });
            sprites.Add(new() { Id = "reference", TextureId = id, X = 0, Z = 0, Width = space.Width, Height = space.Depth, PivotX = 0, PivotY = 0, Frame = 0, Layer = Library.WorldLaw.ReferenceLayer, Rotation = 0, Fit = "contain" });
        }
        if (previewActors > 0)
        {
            textures.Add(new() { Id = "renderer-test-atlas", Columns = 2, CellPixels = 256, Sources = [
                "/assets/village-characters-v1/hero-right.png", "/assets/village-characters-v1/blacksmith-right.png",
                "/assets/village-characters-v1/elder-right.png", "/assets/village-characters-v1/guard-right.png"] });
            for (var i = 0; i < previewActors; i++)
                sprites.Add(new() { Id = $"renderer-test-{i:D3}", TextureId = "renderer-test-atlas", X = space.Width * (.04 + (i % 20 + .5) / 20 * .92),
                    Z = space.Depth * (.04 + (i / 20 + .5) / 13 * .92), Width = Math.Min(space.Width, space.Depth) / 19,
                    Height = Math.Min(space.Width, space.Depth) / 19, PivotX = .5, PivotY = .88, Frame = i % 4, Layer = 0, Rotation = 0, Fit = "stretch" });
        }
        foreach (var placement in project.Placements)
        {
            var prefab = placement.PrefabId is null ? null : project.Prefabs.Single(item => item.Id == placement.PrefabId);
            var components = ResolveComponents(placement, prefab);
            var kind = placement.Kind ?? prefab?.Kind ?? "object";
            resolvedPlacements.Add(new() { Id = placement.Id, Kind = kind, PrefabId = placement.PrefabId, Components = components });
            if (placement.Visible is false) continue;
            var assetId = components.Graphics?.AssetId ?? placement.AssetId;
            var import = project.ComposerImports.SingleOrDefault(x => x.AtlasAssetId == assetId);
            if (!textures.Any(t => t.Id == assetId))
            {
                var asset = project.Assets.Single(a => a.Id == assetId);
                // Authoring uses a single still sprite. Animation manifests and
                // clips stay in the project/package for Play, but the editor
                // never parses or uploads them to the GPU.
                textures.Add(new() { Id = asset.Id, Columns = 1, CellPixels = placement.PrefabId?.StartsWith("prefab-lib-telfaren_volcano_", StringComparison.Ordinal) == true ? 2048 : 256, // a volcano is hundreds of metres wide
                    Sources = [$"/api/foundation/projects/{project.Id}/assets/{asset.Id}"] });
            }
            sprites.Add(new() { Id = placement.Id, TextureId = assetId, X = placement.X, Z = placement.Z, Width = placement.Width, Height = placement.Height,
                PivotX = import?.PivotX ?? .5, PivotY = import?.PivotY ?? 1, Frame = 0, Layer = placement.Layer ?? 0, Rotation = placement.Rotation, Fit = "stretch",
                SourceX = import?.FirstFrameX, SourceY = import?.FirstFrameY, SourceWidth = import?.FirstFrameWidth, SourceHeight = import?.FirstFrameHeight,
                Locked = placement.Locked, Kind = kind, DefaultClip = "", Autoplay = false, FlipX = placement.FlipX == true ? true : null, Tint = placement.Tint });
        }
        // Character appearance for Play: one still frame per character, cut from its Composer atlas.
        var actorTextures = new List<DrawActorTexture>();
        foreach (var character in project.Characters)
        {
            if (character.AssetId is not { Length: > 0 } assetId || !project.Assets.Any(a => a.Id == assetId)) continue;
            if (!textures.Any(t => t.Id == assetId))
            {
                var import = project.ComposerImports.SingleOrDefault(x => x.AtlasAssetId == assetId);
                textures.Add(new() { Id = assetId, Columns = 1, CellPixels = 256, Sources = [$"/api/foundation/projects/{project.Id}/assets/{assetId}"],
                    StillX = import?.FirstFrameX, StillY = import?.FirstFrameY, StillWidth = import?.FirstFrameWidth, StillHeight = import?.FirstFrameHeight });
            }
            actorTextures.Add(new() { CharacterId = character.Id, TextureId = assetId });
        }
        return new() { ProtocolVersion = 1, ProjectId = project.Id, Revision = project.Revision, Width = space.Width, Depth = space.Depth, Ground = space.Ground, GroundMapUri = space.GroundMapAssetId is { } land ? project.Assets.Single(a => a.Id == land).Uri : null, CoverMapUri = space.CoverMapAssetId is { } cover ? project.Assets.Single(a => a.Id == cover).Uri : null, HeightMapUri = space.HeightMapAssetId is { } height ? project.Assets.Single(a => a.Id == height).Uri : null,
            PreviewOnly = true, Textures = textures, Sprites = sprites.OrderBy(s => s.Layer).ThenBy(s => s.Z).ThenBy(s => s.Id, StringComparer.Ordinal).ToList(),
            TerrainStrokes = project.TerrainStrokes, Placements = resolvedPlacements, ActorTextures = actorTextures };
    }
    public static PrefabComponents ResolveComponents(WorldPlacement placement, PrefabDefinition? prefab)
    {
        var inherited = prefab?.Components;
        var overrides = placement.Overrides;
        return new()
        {
            Graphics = overrides?.Graphics ?? inherited?.Graphics ?? new() { AssetId = placement.AssetId, DefaultClip = "", Autoplay = false },
            Physics = overrides?.Physics ?? inherited?.Physics,
            Interaction = overrides?.Interaction ?? inherited?.Interaction,
            Audio = overrides?.Audio ?? inherited?.Audio,
            Vfx = overrides?.Vfx ?? inherited?.Vfx,
            Behavior = overrides?.Behavior ?? inherited?.Behavior,
            Links = overrides?.Links ?? inherited?.Links,
            Light = overrides?.Light ?? inherited?.Light,
            Contents = overrides?.Contents ?? inherited?.Contents,
            Board = overrides?.Board ?? inherited?.Board
        };
    }
}
