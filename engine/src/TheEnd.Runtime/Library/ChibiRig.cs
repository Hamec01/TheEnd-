using System.Text.Json;

namespace TheEnd.Runtime.Library;

public sealed record RigModule(string Id, string Atlas, int[] Rect, bool Mirror, string Slot, string Bone, string Name, string Category, string? WeaponClip, bool TwoHanded, bool Head, double[]? Local, double[] Size);
public sealed record RigBody(string Atlas, int[] Rect, string Bone, double[] Local, double[] Size);
public sealed record RigMouth(int[] Rect, double[] Local, double[] Size);
public sealed record RigLook(string Id, string Name, string Age, int Skin, IReadOnlyDictionary<string, string> Slots, string Sheet, IReadOnlyDictionary<string, int[]> Heads, string? MouthSheet = null, IReadOnlyDictionary<string, RigMouth>? Mouths = null) { /// <summary>How stout this look is, -1 to 1; a character may have its own.</summary>
    public double Girth { get; init; } /// <summary>Its height against an ordinary person of its age.</summary>
    public double Stature { get; init; } = 1; }
public sealed record RigClip(string Name, string Label, double Fps, double DurationMs, bool Loops, IReadOnlyList<IReadOnlyDictionary<string, double[]>> Frames, IReadOnlyList<string> Faces, IReadOnlyDictionary<string, IReadOnlyList<(double TimeMs, string Slot)>> Depth);
/// <summary>A quad in Composer units, feet at the origin: a..f map its local (0..Width, 0..Height) to the character's space.</summary>
public readonly record struct RigQuad(string Module, string Texture, int SourceX, int SourceY, int SourceWidth, int SourceHeight, bool Mirror, double A, double B, double C, double D, double E, double F, double Width, double Height)
{
    /// <summary>For a picture cut out of a larger one: where it lies in it and how large that one is. A face under a mask is the face of a whole head: wounds and the portrait go by the head.</summary>
    public (double X, double Y, double Width, double Height)? CutFrom { get; init; }
    public RigQuad Whole => CutFrom is not { } cut ? this : this with { CutFrom = null, E = E - A * cut.X - C * cut.Y, F = F - B * cut.X - D * cut.Y, Width = cut.Width, Height = cut.Height };
}
/// <summary>What a sprite batch needs: top-left corner, rotation and per-pixel scale, in Composer units.</summary>
public readonly record struct RigSprite(double X, double Y, double Rotation, double ScaleX, double ScaleY, bool FlipHorizontally);

/// <summary>
/// Assembles a chibi from the modular Composer pack: bone poses, shared atlases and per-look head sheets. Pure data: no drawing, so swapping
/// a sword or clothes is only another slot value, and any number of characters can share one look. Rules never read this.
/// </summary>
public sealed class ChibiRig
{
    public const string PackFolder = "chibi-rig-v1";
    public const string LookPrefix = "look:";
    /// <summary>The key among the overrides that says how stout the person is, −1 to 1, and how much of the width that is.</summary>
    public const string Stature = "stature"; public const double Shortest = .7, Tallest = 1.2;
    public const string Girth = "girth"; private const double GirthShare = .24;
    /// <summary>How wide the body is drawn against the painted one.</summary>
    public static double WidthOf(double girth) => 1 + Math.Clamp(girth, -1, 1) * GirthShare;
    /// <summary>Order of depth slots, as Composer's limbDepth.ts.</summary>
    private static readonly Dictionary<string, int> DepthSlots = new(StringComparer.Ordinal)
    {
        ["FAR_BACK"] = 0, ["FAR_LIMB"] = 10, ["BODY_BACK"] = 20, ["BODY"] = 30, ["CROSS_BODY"] = 40, ["NEAR_LIMB"] = 50, ["BODY_FRONT"] = 55, ["HAND_FRONT"] = 60, ["EQUIPMENT_FRONT"] = 70
    };
    private const double BodyOrder = -900, HeadOrder = -790;
    /// <summary>The bare face drawn under a head baked with a hat (Composer has no such quad: it fills holes the bake left).</summary>
    public const string UnderHead = "head-under";
    /// <summary>The part of a bare head cell, as shares of it, that is face under any hat of the pack: from the brow down and between the ears. More would let hair stick out round a helmet.</summary>
    private const double FaceTop = .53, FaceLeft = .335, FaceRight = .715;
    private readonly Func<string, string?> readText;
    private readonly string folder;
    private readonly Dictionary<string, Dictionary<string, RigClip>> ages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> ageFiles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> slotOrder = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string File, int Width, int Height)> atlases = new(StringComparer.Ordinal);
    private readonly double[] headRect;
    private readonly List<RigBody> bodies = [];
    public IReadOnlyDictionary<string, RigModule> Modules { get; }
    public IReadOnlyDictionary<string, RigLook> Looks { get; }

    private ChibiRig(JsonElement root, Func<string, string?> readText, string folder)
    {
        this.readText = readText; this.folder = folder;
        if (root.GetProperty("format").GetString() != "theend-chibi-rig" || root.GetProperty("version").GetInt32() != 1) throw new InvalidDataException("Неизвестный формат пака чиби.");
        headRect = Numbers(root.GetProperty("headRect"));
        foreach (var slot in root.GetProperty("slotOrder").EnumerateObject()) slotOrder[slot.Name] = slot.Value.GetDouble();
        foreach (var atlas in root.GetProperty("atlases").EnumerateObject())
            atlases[atlas.Name] = (Normalize(atlas.Value.GetProperty("file").GetString()!), atlas.Value.GetProperty("width").GetInt32(), atlas.Value.GetProperty("height").GetInt32());
        foreach (var age in root.GetProperty("ages").EnumerateObject()) ageFiles[age.Name] = age.Value.GetString()!;
        foreach (var body in root.GetProperty("bodies").EnumerateArray())
            bodies.Add(new(body.GetProperty("atlas").GetString()!, Ints(body.GetProperty("rect")), body.GetProperty("bone").GetString()!, Numbers(body.GetProperty("local")), Numbers(body.GetProperty("size"))));
        var modules = new Dictionary<string, RigModule>(StringComparer.Ordinal);
        foreach (var item in root.GetProperty("modules").EnumerateObject())
        {
            var m = item.Value;
            modules[item.Name] = new(item.Name, m.GetProperty("atlas").GetString()!, Ints(m.GetProperty("rect")), m.TryGetProperty("mirror", out var mirror) && mirror.GetBoolean(), m.GetProperty("slot").GetString()!, m.GetProperty("bone").GetString()!,
                m.GetProperty("name").GetString()!, m.GetProperty("category").GetString()!, m.TryGetProperty("weaponClip", out var clip) ? clip.GetString() : null,
                m.TryGetProperty("twoHanded", out var two) && two.GetBoolean(), m.TryGetProperty("head", out var head) && head.GetBoolean(),
                m.GetProperty("local").ValueKind == JsonValueKind.Array ? Numbers(m.GetProperty("local")) : null, Numbers(m.GetProperty("size")));
        }
        Modules = new SmithSwords.ModuleBook(modules);
        var looks = new Dictionary<string, RigLook>(StringComparer.Ordinal);
        foreach (var look in root.GetProperty("looks").EnumerateArray())
        {
            var id = look.GetProperty("id").GetString()!;
            looks[id] = new(id, look.GetProperty("name").GetString()!, look.GetProperty("age").GetString()!, look.GetProperty("skin").GetInt32(),
                look.GetProperty("slots").EnumerateObject().ToDictionary(s => s.Name, s => s.Value.GetString()!, StringComparer.Ordinal),
                Normalize(look.GetProperty("sheet").GetString()!), look.GetProperty("heads").EnumerateObject().ToDictionary(h => h.Name, h => Ints(h.Value), StringComparer.Ordinal),
                look.TryGetProperty("mouthSheet", out var mouthSheet) ? Normalize(mouthSheet.GetString()!) : null,
                look.TryGetProperty("mouths", out var mouths) ? mouths.EnumerateObject().ToDictionary(m => m.Name, m => new RigMouth(Ints(m.Value.GetProperty("rect")), Numbers(m.Value.GetProperty("local")), Numbers(m.Value.GetProperty("size"))), StringComparer.Ordinal) : null) { Girth = look.TryGetProperty("girth", out var girth) ? girth.GetDouble() : 0, Stature = look.TryGetProperty("stature", out var stature) ? stature.GetDouble() : 1 };
        }
        Looks = looks;
    }

    /// <summary>Paths are relative to the pack root, e.g. "chibi-rig-v1/manifest.json": the caller decides whether that is a folder or a published package.</summary>
    public static ChibiRig Load(Func<string, string?> readText, string folder = PackFolder)
    {
        var text = readText(Join(folder, "manifest.json")) ?? throw new FileNotFoundException("Нет манифеста пака чиби.");
        using var document = JsonDocument.Parse(text);
        return new(document.RootElement, readText, folder);
    }
    private static string Join(string folder, string file) => folder.Length == 0 ? file : folder + "/" + file;
    private string Normalize(string file) => file.StartsWith("../", StringComparison.Ordinal) ? file[3..] : Join(folder, file);
    private static double[] Numbers(JsonElement array) => array.EnumerateArray().Select(n => n.GetDouble()).ToArray();
    private static int[] Ints(JsonElement array) => array.EnumerateArray().Select(n => n.GetInt32()).ToArray();

    /// <summary>A sword of one's own forging has no sheet: its picture goes by its own name.</summary>
    public string AtlasFile(string atlas) => atlas.StartsWith(SmithSwords.Prefix, StringComparison.Ordinal) ? atlas : atlases[atlas].File;
    public static string? LookOf(string? motionSet) => motionSet is not null && motionSet.StartsWith(LookPrefix, StringComparison.Ordinal) ? motionSet[LookPrefix.Length..] : null;

    /// <summary>Every file a look and the given extra modules need on screen, for a published package.</summary>
    public IEnumerable<string> FilesFor(IEnumerable<string> lookIds, IEnumerable<string> extraModules)
    {
        var files = new SortedSet<string>(StringComparer.Ordinal) { Join(folder, "manifest.json") };
        foreach (var id in lookIds)
        {
            if (!Looks.TryGetValue(id, out var look)) continue;
            files.Add(look.Sheet);
            if (look.MouthSheet is not null) files.Add(look.MouthSheet);
            files.Add(Join(folder, ageFiles[look.Age]));
            files.Add(atlases[bodies[look.Skin].Atlas].File);
            foreach (var moduleId in look.Slots.Values) if (Modules.TryGetValue(moduleId, out var module) && !module.Head) files.Add(atlases[module.Atlas].File);
        }
        foreach (var moduleId in extraModules) if (Modules.TryGetValue(moduleId, out var module) && atlases.ContainsKey(module.Atlas)) files.Add(atlases[module.Atlas].File);
        return files;
    }

    public RigClip? Clip(string age, string name)
    {
        if (!ages.TryGetValue(age, out var clips))
        {
            clips = new(StringComparer.Ordinal);
            if (ageFiles.TryGetValue(age, out var file) && readText(Join(folder, file)) is { } text)
            {
                using var document = JsonDocument.Parse(text);
                foreach (var clip in document.RootElement.EnumerateObject()) clips[clip.Name] = ReadClip(clip.Name, clip.Value);
            }
            ages[age] = clips;
        }
        return clips.GetValueOrDefault(name);
    }
    private static RigClip ReadClip(string name, JsonElement c) => new(name, c.GetProperty("label").GetString() ?? name, c.GetProperty("fps").GetDouble(), c.GetProperty("durationMs").GetDouble(), c.GetProperty("loops").GetBoolean(),
        c.GetProperty("frames").EnumerateArray().Select(IReadOnlyDictionary<string, double[]> (f) => f.EnumerateObject().ToDictionary(b => b.Name, b => Numbers(b.Value), StringComparer.Ordinal)).ToList(),
        c.GetProperty("faces").EnumerateArray().Select(f => f.GetString()!).ToList(),
        c.GetProperty("depth").EnumerateObject().ToDictionary(d => d.Name, IReadOnlyList<(double TimeMs, string Slot)> (d) => d.Value.EnumerateArray().Select(k => (k[0].GetDouble(), k[1].GetString()!)).ToList(), StringComparer.Ordinal));

    public static int FrameAt(RigClip clip, double timeMs)
    {
        var frame = (int)Math.Floor(timeMs * clip.Fps / 1000);
        return clip.Loops ? frame % clip.Frames.Count : Math.Min(frame, clip.Frames.Count - 1);
    }

    /// <summary>The attack clip of a weapon when the pack has one for this age.</summary>
    public string AttackClip(string age, string? mainModule, string fallback) =>
        mainModule is not null && Modules.TryGetValue(mainModule, out var module) && module.WeaponClip is { } clip && Clip(age, clip) is not null ? clip : fallback;

    /// <summary>
    /// The quads of one frame, back to front. Overrides replace a slot's module; null empties the slot. A head for a hat the look has no cell for
    /// falls back to the bare head with the hat on top, so equipping anything works, slightly less exactly.
    /// </summary>
    public List<RigQuad> Compose(string lookId, IReadOnlyDictionary<string, string?>? overrides, RigClip clip, int frame)
    {
        var look = Looks[lookId];
        var pose = clip.Frames[frame];
        string? Equipped(string slot) => overrides is not null && overrides.TryGetValue(slot, out var value) ? value : look.Slots.GetValueOrDefault(slot);
        var timeMs = frame * 1000 / clip.Fps;
        // Thin or stout: the body and what is worn on it are narrowed or widened together, about the middle; head and hands stay.
        var girth = overrides is not null && overrides.TryGetValue(Girth, out var given) && double.TryParse(given, System.Globalization.CultureInfo.InvariantCulture, out var stout) ? WidthOf(stout) : WidthOf(look.Girth);
        double[] Fitted(double[] local, string bone) => girth == 1 || bone != "chest" ? local : [local[0] * girth, local[1], local[2] * girth, local[3], local[4] * girth, local[5]];
        var rows = new List<(int Depth, int Segment, double Order, RigQuad Quad)>(8);
        void Add(string slot, int defaultDepth, RigQuad quad, double order)
        {
            var (depth, segment) = (defaultDepth, 0);
            if (clip.Depth.TryGetValue(slot, out var keys))
            {
                var found = false; var chosen = "";
                foreach (var (time, name) in keys) if (time <= timeMs) { chosen = name; found = true; }
                if (found) { depth = DepthSlots[chosen]; segment = -1; }
            }
            rows.Add((depth, segment, order, quad));
        }
        RigQuad Placed(string id, string bone, double[] local, string texture, int[] rect, bool mirror, double width, double height)
        {
            var m = pose[bone];
            return new(id, texture, rect[0], rect[1], rect[2], rect[3], mirror,
                m[0] * local[0] + m[2] * local[1], m[1] * local[0] + m[3] * local[1], m[0] * local[2] + m[2] * local[3], m[1] * local[2] + m[3] * local[3],
                m[0] * local[4] + m[2] * local[5] + m[4], m[1] * local[4] + m[3] * local[5] + m[5], width, height);
        }
        var main = Equipped("token_main");
        var hat = Equipped("token_headgear");
        foreach (var slot in slotOrder.Keys)
        {
            if (Equipped(slot) is not { } id || !Modules.TryGetValue(id, out var module) || module.Local is null || module.Head) continue;
            if (slot == "token_off" && main is not null && Modules.TryGetValue(main, out var held) && held.TwoHanded) continue;
            if (slot == "token_projectile" && main != "weapons_0") continue;
            Add(slot, DepthSlots["BODY"], Placed(id, module.Bone, Fitted(module.Local, module.Bone), AtlasFile(module.Atlas), module.Rect, module.Mirror, module.Size[0], module.Size[1]), slotOrder[slot]);
        }
        if (Equipped("token_torso") is null)
        {
            var body = bodies[look.Skin];
            Add("", DepthSlots["BODY"], Placed("body", body.Bone, Fitted(body.Local, body.Bone), atlases[body.Atlas].File, body.Rect, false, body.Size[0], body.Size[1]), BodyOrder);
        }
        var face = frame < clip.Faces.Count ? clip.Faces[frame] : "neutral";
        var headFace = face.Split(':')[0];
        var baked = look.Heads.TryGetValue((hat ?? "") + "/" + headFace, out var cell);
        if (!baked) cell = look.Heads.GetValueOrDefault("/" + headFace) ?? look.Heads.GetValueOrDefault("/neutral");
        // A head baked with a hat can have holes where the bake cut the face away under the helmet: the bare face goes underneath, so no
        // ground shows through the eyes. It is the same cell size and place, one more quad per helmeted figure.
        if (baked && hat is not null && (look.Heads.GetValueOrDefault("/" + headFace) ?? look.Heads.GetValueOrDefault("/neutral")) is { } bare)
        {
            int down = (int)(bare[3] * FaceTop), from = (int)(bare[2] * FaceLeft), wide = (int)(bare[2] * FaceRight) - from;
            Add("", DepthSlots["BODY_FRONT"], Placed(UnderHead, "head", [1, 0, 0, 1, headRect[0] + headRect[2] * from / bare[2], headRect[1] + headRect[3] * down / bare[3]], look.Sheet,
                [bare[0] + from, bare[1] + down, wide, bare[3] - down], false, headRect[2] * wide / bare[2], headRect[3] * (bare[3] - down) / bare[3]), HeadOrder - .5);
        }
        // A loose mask closes the head: only the face shows from under it, for hair would stick out through the iron and brows over the slits.
        if (!baked && cell is not null && hat is not null && Modules.TryGetValue(hat, out var mask) && mask.Head && mask.Local is not null)
        {
            var right = Math.Min(FaceRight, (mask.Local[4] + mask.Size[0] - 5 - headRect[0]) / headRect[2]); int down = (int)(cell[3] * FaceTop), from = (int)(cell[2] * FaceLeft), wide = (int)(cell[2] * right) - from;
            Add("", DepthSlots["BODY_FRONT"], Placed("head", "head", [1, 0, 0, 1, headRect[0] + headRect[2] * from / cell[2], headRect[1] + headRect[3] * down / cell[3]], look.Sheet,
                [cell[0] + from, cell[1] + down, wide, cell[3] - down], false, headRect[2] * wide / cell[2], headRect[3] * (cell[3] - down) / cell[3])
                with { CutFrom = (headRect[2] * from / cell[2], headRect[3] * down / cell[3], headRect[2], headRect[3]) }, HeadOrder);
        }
        else if (cell is not null)
            Add("", DepthSlots["BODY_FRONT"], Placed("head", "head", [1, 0, 0, 1, headRect[0], headRect[1]], look.Sheet, cell, false, headRect[2], headRect[3]), HeadOrder);
        if (look.Mouths is not null && look.MouthSheet is not null)
        {
            // A known closed helmet has no mouth cell. Unknown loose hats cover the bare mouth as they cover the bare head.
            var mouthHat = look.Heads.ContainsKey((hat ?? "") + "/neutral") ? hat ?? "" : "";
            var mouth = look.Mouths.GetValueOrDefault(mouthHat + "/" + face) ?? (face.Contains(':') ? look.Mouths.GetValueOrDefault(mouthHat + "/neutral" + face[face.IndexOf(':')..]) : null) ?? look.Mouths.GetValueOrDefault(mouthHat + "/" + headFace);
            if (mouth is not null) Add("", DepthSlots["BODY_FRONT"], Placed("mouth", "head", mouth.Local, look.MouthSheet, mouth.Rect, false, mouth.Size[0], mouth.Size[1]), HeadOrder + .25);
        }
        if (!baked && hat is not null && Modules.TryGetValue(hat, out var loose) && loose.Local is not null)
            Add("", DepthSlots["BODY_FRONT"], Placed(hat, loose.Bone, loose.Local, atlases[loose.Atlas].File, loose.Rect, loose.Mirror, loose.Size[0], loose.Size[1]), slotOrder["token_headgear"]);
        // Short or tall: the whole figure grows from its feet.
        var tall = overrides is not null && overrides.TryGetValue(Stature, out var set) && double.TryParse(set, System.Globalization.CultureInfo.InvariantCulture, out var height) ? Math.Clamp(height, Shortest, Tallest) : look.Stature;
        RigQuad Grown(RigQuad q) => tall == 1 ? q : q with { A = q.A * tall, B = q.B * tall, C = q.C * tall, D = q.D * tall, E = q.E * tall, F = q.F * tall };
        return rows.OrderBy(r => r.Depth).ThenBy(r => r.Segment).ThenBy(r => r.Order).Select(r => Grown(r.Quad)).ToList();
    }

    private readonly Dictionary<(string Look, string Worn, RigClip Clip, int Frame), List<RigQuad>> frames = [];
    private readonly Lock framesGate = new();
    /// <summary>Assembled frames kept for reuse; cleared when it grows past this, so memory stays bounded however many variants walk around.</summary>
    public const int FrameCacheLimit = 20000;
    public int CachedFrames { get { lock (framesGate) return frames.Count; } }
    /// <summary>Overrides as one key: the same clothes give the same key whatever the dictionary order.</summary>
    public static string WornKey(IReadOnlyDictionary<string, string?>? overrides) =>
        overrides is null || overrides.Count == 0 ? "" : string.Join(";", overrides.OrderBy(o => o.Key, StringComparer.Ordinal).Select(o => o.Key + "=" + o.Value));
    /// <summary>
    /// The same quads as <see cref="Compose"/>, assembled once per look, clothes, clip and frame. Characters that share a variant (copies, Р19)
    /// share the frames too, so 250 walking NPCs cost a lookup each instead of an assembly. The result must not be changed by the caller.
    /// </summary>
    public IReadOnlyList<RigQuad> ComposeCached(string lookId, IReadOnlyDictionary<string, string?>? overrides, RigClip clip, int frame, string? wornKey = null)
    {
        var key = (lookId, wornKey ?? WornKey(overrides), clip, frame);
        lock (framesGate) if (frames.TryGetValue(key, out var ready)) return ready;
        var made = Compose(lookId, overrides, clip, frame);
        lock (framesGate)
        {
            if (frames.Count >= FrameCacheLimit) frames.Clear();
            frames[key] = made;
        }
        return made;
    }

    /// <summary>A place on a quad, as shares of its width and height, in the character's space.</summary>
    public static (double X, double Y) PointOn(in RigQuad quad, double u, double v, bool left)
    {
        var (x, y) = (u * quad.Width, v * quad.Height); var atX = quad.A * x + quad.C * y + quad.E;
        return (left ? -atX : atX, quad.B * x + quad.D * y + quad.F);
    }
    /// <summary>A direction given for the quad standing upright, turned as the quad is turned; one long.</summary>
    public static (double X, double Y) WayOn(in RigQuad quad, double x, double y, bool left)
    {
        var along = Math.Sqrt(quad.A * quad.A + quad.B * quad.B); var (cos, sin) = along > 1e-9 ? (quad.A / along, quad.B / along) : (1, 0);
        var wayX = x * cos - y * sin; return (left ? -wayX : wayX, x * sin + y * cos);
    }

    /// <summary>
    /// A sprite batch cannot draw reflected geometry, so reflection becomes a texture flip around the quad's far edge. Drawing left mirrors the whole
    /// character around its feet. Shear cannot be drawn and is dropped: at most 5.5 degrees in one child clip of the pack.
    /// </summary>
    public static RigSprite ToSprite(in RigQuad quad, bool left)
    {
        var (a, b, c, d, e, f) = (quad.A, quad.B, quad.C, quad.D, quad.E, quad.F);
        if (left) { a = -a; c = -c; e = -e; }
        var flip = quad.Mirror;
        if (a * d - b * c < 0)
        {
            e += a * quad.Width; f += b * quad.Width;
            a = -a; b = -b; flip = !flip;
        }
        return new(e, f, Math.Atan2(b, a), Math.Sqrt(a * a + b * b) * quad.Width / quad.SourceWidth, Math.Sqrt(c * c + d * d) * quad.Height / quad.SourceHeight, flip);
    }
}
