using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// Which picture of broken ground a blow leaves: chosen by the ground under it, for every skill alike. A picture is named after the ordinary
/// one with the ground added, "ground_crack_snow"; where there is none yet, the ordinary one (bare soil) is shown.
/// </summary>
public static class GroundLook
{
    public const string Soil = "soil", Grass = "grass", Sand = "sand", Stone = "stone", Snow = "snow", Water = "water";
    /// <summary>The look of a kind of ground from the map. Nothing painted there is grass, as it is drawn.</summary>
    public static string Of(TerrainMaterial? ground) => ground switch
    {
        null => Grass,
        { Water: true } => Water,
        { Id: "snow" or "forest_snow" or "mount_snow" } => Snow,
        { Id: "sand" or "desert" or "bonesand" or "duskdesert" or "rocksand" or "forest_oasis" or "mount_sand" } => Sand,
        { Id: "rock" or "gravel" or "redstone" or "ashstone" or "saltflat" or "basalt" or "mount_rock" or "mount_mesa" or "mount_volcano" } => Stone,
        { Id: "dirt" or "redclay" or "field" or "road" or "mud" or "swamp" or "forest_swamp" or "walkable" } => Soil,
        _ => Grass
    };
    /// <summary>A cave and a forge are of stone; the floor of a house is taken for bare soil until it has a picture of its own.</summary>
    public static string Of(RoomDefinition room) => room.Kind is "cave" or "forge" ? Stone : Soil;
    public static string Picture(string picture, string look, Func<string, bool> has) => look != Soil && has(picture + "_" + look) ? picture + "_" + look : picture;
}
