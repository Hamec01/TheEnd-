using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>One kind of thing that grows in a cover: a library picture, its usual height (m) and the picture's width to height.</summary>
public sealed record CoverPlant(string LibraryId, double Height, double Aspect, string Group = "trees")
{
    public bool Mountain => Group == "mountains";
}
/// <summary>A layer of a cover: about one plant for every square of this side (m), a share of the squares left empty.</summary>
public sealed record CoverRow(double Spacing, double Density, params CoverPlant[] Plants);

/// <summary>What each forest and mountain brush consists of. The brush itself is a <see cref="TerrainMaterial"/> of kind "forest" or "mountain".</summary>
public static class TerrainCovers
{
    public const string None = "cover_erase";
    private static CoverPlant Tree(string id, double aspect, double height = 5.6) => new((id.StartsWith("tree_", StringComparison.Ordinal) ? "composer_" : "nature_v1_") + id, height, aspect);
    private static CoverPlant Bush(string id, double aspect) => new("nature_v1_" + id, 1.45, aspect, "bushes");
    private static CoverPlant Range(string id, double aspect, double height) => new("nature_v1_" + id + "_range", height, aspect, "mountains");
    private static readonly CoverPlant Oak = Tree("tree_oak", .865), Pine = Tree("tree_pine", .648), Birch = Tree("tree_birch", .563), Elm = Tree("elm", 1.102), Maple = Tree("maple", 1.089), Autumn = Tree("maple_autumn", 1.109),
        Aspen = Tree("aspen", .591), Willow = Tree("willow", 1.097), Poplar = Tree("poplar", .348, 7), Alder = Tree("alder", .951), Rowan = Tree("rowan", .982), Chestnut = Tree("chestnut", .95), Apple = Tree("apple", 1.091), Cherry = Tree("cherry", 1.1),
        Spruce = Tree("spruce", .725, 6.5), Fir = Tree("fir", .661, 6.5), Larch = Tree("larch", .817), Cedar = Tree("cedar", 1.103), Juniper = Tree("juniper_tree", 1.1), Dead = Tree("dead_tree", .939), SnowSpruce = Tree("snow_spruce", .66, 6.2);
    private static readonly CoverPlant Fern = Bush("fern", 1.13), Hazel = Bush("hazel", 1.1), Heather = Bush("heather", 1.53), Scrub = Bush("dry_scrub", 1.24), SnowBush = Bush("snow_bush", 1.23), Rosehip = Bush("rosehip", 1.08);
    private static CoverRow[] Mountains(params (string Id, double Aspect)[] kinds) =>
        [new(32, .92, [.. kinds.Select(k => Range(k.Id, k.Aspect, 40))]), new(16, .35, [.. kinds.Select(k => Range(k.Id, k.Aspect, 13))])];

    public static readonly IReadOnlyDictionary<string, CoverRow[]> Rows = new Dictionary<string, CoverRow[]>(StringComparer.Ordinal)
    {
        ["forest_leaf"] = [new(4, .72, Oak, Elm, Maple, Birch, Alder, Chestnut, Oak, Aspen), new(8, .5, Fern, Hazel)],
        ["forest_pine"] = [new(4, .75, Spruce, Fir, Pine, Spruce, Fir, Pine, Birch), new(8, .4, Fern, Heather)],
        ["forest_mixed"] = [new(4, .6, Oak, Pine, Birch, Autumn, Larch, Maple, Rowan, Spruce), new(8, .4, Hazel, Heather)],
        ["forest_snow"] = [new(4, .65, SnowSpruce), new(8, .25, SnowBush)],
        ["forest_tundra"] = [new(8, .75, Dead, SnowSpruce, Dead), new(8, .3, SnowBush)],
        ["forest_swamp"] = [new(8, .9, Willow, Dead, Alder, Willow), new(8, .5, Fern, Fern, Juniper)],
        ["forest_oasis"] = [new(4, .45, Cedar, Juniper, Poplar, Willow), new(8, .4, Fern, Rosehip)],
        ["forest_bloom"] = [new(4, .6, Cherry, Cherry, Apple, Cherry, Rowan), new(8, .5, Rosehip)],
        ["forest_dry"] = [new(8, .5, Juniper, Dead), new(8, .5, Scrub)],
        ["mount_snow"] = Mountains(("snow", 2.253), ("glacier", 1.537)),
        ["mount_rock"] = Mountains(("granite", 1.659), ("basalt", 1.556), ("limestone", 1.499)),
        ["mount_green"] = Mountains(("green", 1.502), ("forest", 1.556)),
        ["mount_sand"] = Mountains(("sandstone", 1.577), ("sandstone", 1.577), ("mesa", 1.616)),
        ["mount_mesa"] = Mountains(("mesa", 1.616)),
        ["mount_volcano"] = Mountains(("volcanic", 1.729), ("volcanic", 1.729), ("basalt", 1.556))
    };
    /// <summary>The most a picture can reach above its ground line and to its side, metres.</summary>
    public static readonly double Tall = Rows.Values.SelectMany(r => r).SelectMany(r => r.Plants).Max(p => p.Height) * Tallest, Wide = Rows.Values.SelectMany(r => r).SelectMany(r => r.Plants).Max(p => p.Height * p.Aspect) * Tallest / 2;
    internal const double Tallest = 1.2, Smallest = .8;
}

/// <summary>A tree, bush or mountain standing on the map. X and Z are the middle of its ground line.</summary>
public readonly record struct CoverItem(CoverPlant Plant, double X, double Z, double Height, bool Flip)
{
    public double Width => Height * Plant.Aspect;
    /// <summary>What stops the hero, by the same law as a placed object; null when one walks through.</summary>
    public PhysicsComponent? Footprint => WorldLaw.Walkable(Plant.LibraryId) ? null : WorldLaw.Footprint("environment", Plant.Group, Width);
}
/// <summary>A place kept free: a house, a person, the hero's start.</summary>
public readonly record struct CoverClearing(double X, double Z, double Radius);

/// <summary>
/// Forests and mountains of a world. The world keeps only the painted areas; every tree is worked out from its place when it is
/// needed, always the same one, so a million trees cost nothing until somebody comes near. The picture and the rules ask this one class.
/// Nothing grows in water, on a road or where an object stands.
/// </summary>
public sealed class CoverField
{
    public const double ChunkMeters = 32;
    private const int Kept = 4096;
    private readonly IReadOnlyList<TerrainStroke> ground, covers; private readonly GroundLayer? land, area; private readonly TerrainMaterial? bottom; private readonly double width, depth;
    private readonly CoverClearing[] allFree; private readonly ChunkGrid<CoverClearing> clearings = new(64);
    private readonly Dictionary<(int X, int Z), (CoverItem[] Items, long Used)> chunks = []; private long clock;

    public CoverField(IReadOnlyList<TerrainStroke> strokes, GroundLayer? land, TerrainMaterial? bottom, GroundLayer? area, IEnumerable<CoverClearing> keepFree, double width, double depth)
    {
        (this.land, this.bottom, this.area, this.width, this.depth) = (land, bottom, area, width, depth);
        covers = [.. strokes.Where(s => TerrainMaterials.Find(s.Material)?.IsCover == true)];
        ground = [.. strokes.Where(s => TerrainMaterials.Find(s.Material)?.Kind is "paint" or "erase")];
        allFree = [.. keepFree]; foreach (var free in allFree) clearings.Add(free, free.X, free.Z, free.Radius + TerrainCovers.Tall);
        Empty = area is null && covers.Count == 0;
    }
    /// <summary>No forest or mountain anywhere.</summary>
    public bool Empty { get; }
    /// <summary>Every cover that may occur in this world.</summary>
    public IEnumerable<string> Kinds => covers.Select(s => s.Material).Concat(area?.Map.Materials.Select(m => m.Id) ?? []).Where(TerrainCovers.Rows.ContainsKey).Distinct();

    /// <summary>The place a placement keeps free, or null when things may grow over it (a road tile, a flower).</summary>
    public static CoverClearing? Clearing(string? kind, double x, double z, double height, PhysicsComponent? physics, double rotation, bool flip)
    {
        if (kind is "npc" or "spawn") return new(x, z, 3);
        if (physics is not { Solid: true }) return null;
        var (cx, cz) = WorldLaw.FootprintCenter(kind, x, z, height, physics, rotation, flip);
        return new(cx, cz, 1.5 + (physics.Shape == "circle" ? physics.Radius : Math.Sqrt(physics.Width * physics.Width + physics.Depth * physics.Depth) / 2));
    }

    /// <summary>Every place of a world where nothing grows: houses, people and the start. The editor and the game both ask here.</summary>
    public static List<CoverClearing> Clearings(ProjectDocument project)
    {
        var prefabs = project.Prefabs.ToDictionary(p => p.Id, StringComparer.Ordinal); var found = new List<CoverClearing>(); var start = false;
        foreach (var p in project.Placements)
        {
            var prefab = p.PrefabId is { } id ? prefabs.GetValueOrDefault(id) : null; var kind = p.Kind ?? prefab?.Kind ?? "object"; start |= kind == "spawn";
            if (Clearing(kind, p.X, p.Z, p.Height, ProjectPresentation.ResolveComponents(p, prefab).Physics, p.Rotation, p.FlipX == true) is { } free) found.Add(free);
        }
        if (!start) found.Add(new(project.Spaces[0].Width / 2, project.Spaces[0].Depth / 2, 3));
        return found;
    }
    /// <summary>A number that changes when the free places in a rectangle change.</summary>
    public int ClearingsKey(double x0, double z0, double x1, double z1)
    {
        var hash = new HashCode(); foreach (var free in allFree) if (free.X + free.Radius > x0 && free.X - free.Radius < x1 && free.Z + free.Radius > z0 && free.Z - free.Radius < z1) hash.Add(free);
        return hash.ToHashCode();
    }

    /// <summary>The trees and mountains whose ground line lies in the rectangle, from far to near.</summary>
    public List<CoverItem> Items(double x0, double z0, double x1, double z1)
    {
        var found = new List<CoverItem>(); if (Empty) return found;
        x0 = Math.Max(0, x0); z0 = Math.Max(0, z0); x1 = Math.Min(width, x1); z1 = Math.Min(depth, z1);
        lock (chunks)
        {
            clock++;
            for (var cz = (int)Math.Floor(z0 / ChunkMeters); cz * ChunkMeters < z1; cz++)
                for (var cx = (int)Math.Floor(x0 / ChunkMeters); cx * ChunkMeters < x1; cx++)
                {
                    var items = chunks.TryGetValue((cx, cz), out var ready) ? ready.Items : [.. new Region(this, cx * ChunkMeters, cz * ChunkMeters, (cx + 1) * ChunkMeters, (cz + 1) * ChunkMeters).Grow(row => row)];
                    chunks[(cx, cz)] = (items, clock);
                    foreach (var item in items) if (item.X >= x0 && item.X < x1 && item.Z >= z0 && item.Z < z1) found.Add(item);
                }
            if (chunks.Count > Kept) foreach (var old in chunks.OrderBy(c => c.Value.Used).Take(Kept / 2).Select(c => c.Key).ToList()) chunks.Remove(old);
        }
        found.Sort((a, b) => a.Z.CompareTo(b.Z)); return found;
    }
    /// <summary>The same without keeping anything: for pictures of large squares.</summary>
    internal Region Over(double x0, double z0, double x1, double z1) => new(this, Math.Max(0, x0), Math.Max(0, z0), Math.Min(width, x1), Math.Min(depth, z1));

    /// <summary>The strokes near one rectangle, so that a point is not asked against the whole world.</summary>
    internal sealed class Region
    {
        private readonly CoverField field; private readonly double x0, z0, x1, z1; private readonly TerrainStroke[] ground, covers;
        public Region(CoverField field, double x0, double z0, double x1, double z1)
        {
            (this.field, this.x0, this.z0, this.x1, this.z1) = (field, x0, z0, x1, z1);
            TerrainStroke[] Near(IReadOnlyList<TerrainStroke> all, double more) => [.. all.Where(s => TerrainRaster.Reaches(s, x0 - more, z0 - more, x1 + more, z1 + more))];
            covers = Near(field.covers, 0); ground = Near(field.ground, (x1 - x0) / 4 + TerrainCovers.Wide);
        }
        /// <summary>The cover painted at a point, whatever the ground is; null: bare.</summary>
        public string? CoverAt(double x, double z)
        {
            for (var i = covers.Length - 1; i >= 0; i--) if (TerrainRaster.Under(covers[i], x, z)) return covers[i].Material is var id && id != TerrainCovers.None ? id : null;
            return field.area?.At(x, z).Id is { } drawn && drawn != TerrainCovers.None ? drawn : null;
        }
        private TerrainMaterial? GroundAt(double x, double z)
        {
            for (var i = ground.Length - 1; i >= 0; i--)
                if (TerrainRaster.Under(ground[i], x, z)) { if (ground[i].Material == "erase") break; return TerrainMaterials.Find(ground[i].Material); }
            return field.land?.At(x, z) ?? field.bottom;
        }
        private List<string> Present()
        {
            var found = new HashSet<string>(covers.Select(s => s.Material), StringComparer.Ordinal);
            field.area?.Collect(x0, z0, x1, z1, found);
            return [.. found.Where(TerrainCovers.Rows.ContainsKey).Order(StringComparer.Ordinal)];
        }
        public IEnumerable<CoverItem> Grow(Func<CoverRow, CoverRow?> drawn)
        {
            foreach (var cover in Present())
            {
                var rows = TerrainCovers.Rows[cover];
                for (var r = 0; r < rows.Length; r++)
                {
                    if (drawn(rows[r]) is not { } row) continue; var s = row.Spacing;
                    for (var j = (int)Math.Floor(z0 / s) - 1; j * s < z1 + s; j++)
                        for (var i = (int)Math.Floor(x0 / s) - 1; i * s < x1 + s; i++)
                            if (Plant(row, i, j, r) is { } item && item.X >= x0 && item.X < x1 && item.Z >= z0 && item.Z < z1 && CoverAt(item.X, item.Z) == cover && Free(item)) yield return item;
                }
            }
        }
        private bool Free(in CoverItem item)
        {
            if (GroundAt(item.X, item.Z) is { } here && (here.Water || here.Id == "road")) return false;
            if (item.Plant.Mountain) foreach (var side in new[] { -.4, -.2, .2, .4 }) if (GroundAt(item.X + item.Width * side, item.Z - item.Width * .1) is { Water: true }) return false;
            foreach (var free in field.clearings.Near(item.X, item.Z, 0))
                if (item.Plant.Mountain
                    // A mountain must not stand on a house nor hide it.
                    ? Math.Abs(free.X - item.X) < item.Width / 2 + free.Radius && free.Z < item.Z + free.Radius && free.Z > item.Z - item.Height - free.Radius
                    : (free.X - item.X) * (free.X - item.X) + (free.Z - item.Z) * (free.Z - item.Z) < free.Radius * free.Radius) return false;
            return true;
        }
    }

    /// <summary>The plant of one square of a row's grid, the same every time; null where the square stays empty.</summary>
    internal static CoverItem? Plant(CoverRow row, int i, int j, int seed)
    {
        static double Roll(int x, int y, int k) { unchecked { var h = (uint)(x * 374761393 + y * 668265263 + k * 974634777); h = (h ^ (h >> 13)) * 1274126177; h = (h ^ (h >> 16)) * 2246822519; h ^= h >> 13; return h / (uint.MaxValue + 1.0); } }
        seed = seed * 8 + (int)row.Spacing * 64;
        if (Roll(i, j, seed) >= row.Density) return null;
        var plant = row.Plants[(int)(Roll(i, j, seed + 1) * row.Plants.Length)];
        double x = (i + .5 + ((j & 1) == 0 ? -.25 : .25) + (Roll(i, j, seed + 2) - .5) * .7) * row.Spacing, z = (j + .5 + (Roll(i, j, seed + 3) - .5) * .8) * row.Spacing;
        return new(plant, x, z, plant.Height * (TerrainCovers.Smallest + (TerrainCovers.Tallest - TerrainCovers.Smallest) * Roll(i, j, seed + 4)), Roll(i, j, seed + 5) < .5);
    }
}

/// <summary>A cover picture on a square canvas (top left corner), straight alpha, with its smaller copies down to one pixel.</summary>
public sealed record CoverPicture(int Size, int Width, int Height, IReadOnlyList<byte[]> Levels)
{
    public static CoverPicture Make(byte[] rgba, int width, int height, int size)
    {
        if (width > size || height > size) throw new InvalidDataException("Картинка больше холста.");
        var canvas = new byte[size * size * 4]; for (var y = 0; y < height; y++) Array.Copy(rgba, y * width * 4, canvas, y * size * 4, width * 4);
        var levels = new List<byte[]> { canvas }; for (var s = size; s > 1; s /= 2) levels.Add(TerrainRaster.Half(levels[^1], s));
        // Empty points take the colour beside them: otherwise the soft edge of a tree mixes with black.
        for (var l = levels.Count - 2; l >= 0; l--)
        {
            var side = size >> l; var fine = levels[l]; var coarse = levels[l + 1];
            for (var y = 0; y < side; y++) for (var x = 0; x < side; x++) { var i = (y * side + x) * 4; if (fine[i + 3] != 0) continue; var o = (y / 2 * (side / 2) + x / 2) * 4; fine[i] = coarse[o]; fine[i + 1] = coarse[o + 1]; fine[i + 2] = coarse[o + 2]; }
        }
        return new(size, width, height, levels);
    }
    /// <summary>Only the copies up to this size: what far pictures need.</summary>
    public CoverPicture UpTo(int size)
    {
        var skip = 0; while (Size >> skip > size) skip++;
        return new(Size >> skip, Math.Max(1, Width >> skip), Math.Max(1, Height >> skip), [.. Levels.Skip(skip)]);
    }
}

/// <summary>Draws forests and mountains into the baked ground for the far view; close up they are drawn one by one.</summary>
public static class CoverRaster
{
    /// <summary>The finest detail (px/m) with the covers baked in.</summary>
    public const double Finest = 8;

    /// <summary>
    /// How many times larger than life a layer is drawn at a detail: from far away a forest is fewer and bigger trees, as on a drawn map,
    /// not a grey noise of points. One when the things are large enough to be seen as they are.
    /// </summary>
    public static double Scale(CoverRow row, double detail)
    {
        double tall = row.Plants.Max(p => p.Height) * detail, wanted = row.Plants[0].Mountain ? 40 : 9; var scale = 1.0;
        if (row.Plants[0].Mountain) tall = 40 * detail; // small peaks stay small beside the big ones
        while (tall * scale < wanted) scale *= 2;
        return scale;
    }
    /// <summary>How far beyond its place a thing drawn at this detail can reach, metres.</summary>
    public static double Reach(double detail) => Math.Max(Math.Max(TerrainCovers.Wide, TerrainCovers.Tall) * (detail >= 1 ? 1 : 1 / detail), 8 * 1.2 * 18 / detail);

    /// <summary>Paints the covers over a baked square.</summary>
    public static void Draw(byte[] rgba, double x0, double z0, double size, int pixels, CoverField field, Func<string, CoverPicture?> pictureOf)
    {
        if (field.Empty) return;
        double detail = pixels / size, reach = Reach(detail);
        var items = field.Over(x0 - reach, z0, x0 + size + reach, z0 + size + reach).Grow(row =>
        {
            if (row.Plants[0].Group == "bushes" && detail < 4) return null;
            var scale = Scale(row, detail); return scale == 1 ? row : new(row.Spacing * scale, row.Density, [.. row.Plants.Select(p => p with { Height = p.Height * scale })]);
        }).ToList();
        items.Sort((a, b) => a.Z.CompareTo(b.Z));
        foreach (var item in items) if (pictureOf(item.Plant.LibraryId) is { } picture) Put(rgba, pixels, picture, (item.X - x0) * detail, (item.Z - z0) * detail, item.Width * detail, item.Height * detail, item.Flip);
    }

    private static void Put(byte[] rgba, int pixels, CoverPicture picture, double x, double z, double width, double height, bool flip)
    {
        double left = x - width / 2, top = z - height; int x0 = Math.Max(0, (int)Math.Floor(left)), x1 = Math.Min(pixels, (int)Math.Ceiling(left + width)), y0 = Math.Max(0, (int)Math.Floor(top)), y1 = Math.Min(pixels, (int)Math.Ceiling(z));
        if (x0 >= x1 || y0 >= y1) return;
        var level = 0; while (level < picture.Levels.Count - 1 && (picture.Height >> (level + 1)) >= height) level++;
        var side = picture.Size >> level; var source = picture.Levels[level]; double w = (double)picture.Width / (1 << level), h = (double)picture.Height / (1 << level);
        for (var y = y0; y < y1; y++)
            for (var px = x0; px < x1; px++)
            {
                double u = (px + .5 - left) / width, v = (y + .5 - top) / height; if (u < 0 || u >= 1 || v < 0 || v >= 1) continue; if (flip) u = 1 - u;
                double fx = u * w - .5, fy = v * h - .5; int ix = (int)Math.Floor(fx), iy = (int)Math.Floor(fy); fx -= ix; fy -= iy; double r = 0, g = 0, b = 0, a = 0;
                for (var k = 0; k < 4; k++)
                {
                    int sx = ix + (k & 1), sy = iy + (k >> 1); if (sx < 0 || sy < 0 || sx >= side || sy >= side) continue;
                    var i = (sy * side + sx) * 4; var part = ((k & 1) == 0 ? 1 - fx : fx) * ((k >> 1) == 0 ? 1 - fy : fy) * source[i + 3]; r += source[i] * part; g += source[i + 1] * part; b += source[i + 2] * part; a += part;
                }
                if (a >= 1) Mix(rgba, (y * pixels + px) * 4, r / a, g / a, b / a, a / 255);
            }
    }
    private static void Mix(byte[] rgba, int o, double r, double g, double b, double a)
    {
        var under = rgba[o + 3] / 255.0 * (1 - a); var all = a + under; if (all <= 0) return;
        rgba[o] = (byte)((r * a + rgba[o] * under) / all + .5); rgba[o + 1] = (byte)((g * a + rgba[o + 1] * under) / all + .5); rgba[o + 2] = (byte)((b * a + rgba[o + 2] * under) / all + .5); rgba[o + 3] = (byte)(all * 255 + .5);
    }
}
