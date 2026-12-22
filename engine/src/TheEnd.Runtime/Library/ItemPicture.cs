using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// What an item looks like in a shop or a bag: the icon its author chose, else the very picture the character holds or wears, so what is
/// bought is what is then seen. Null when it has neither.
/// </summary>
public sealed record ItemPicture(AssetRef? Icon, string? RigFile, int[]? Cell)
{
    public static ItemPicture? Of(ProjectDocument project, ChibiRig? rig, ItemDefinition item)
    {
        if (item.IconAssetId is { } icon && project.Assets.FirstOrDefault(a => a.Id == icon) is { } asset) return new(asset, null, null);
        return item.VisualModuleId is { } id && rig is not null && rig.Modules.TryGetValue(id, out var module) ? new(null, rig.AtlasFile(module.Atlas), module.Rect) : null;
    }
    /// <summary>Long things, a sword or a spear, are laid across the square: upright they would be a thin line in it.</summary>
    public bool Slanted => Cell is { } c && c[3] > c[2] * 1.7;
}
