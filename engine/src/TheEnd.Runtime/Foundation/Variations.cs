using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Foundation;

/// <summary>One choice of a variant: the slot and the part that fills it.</summary>
public sealed record VariantChoice(string SlotId, VariationPart Part);
/// <summary>What a template gives for one seed. Problems are words for the author, never exceptions.</summary>
public sealed record Variant(string TemplateId, long Seed, IReadOnlyList<VariantChoice> Parts, VariationPalette? Palette, IReadOnlyList<string> Problems)
{
    public VariationPart? In(string slotId) => Parts.FirstOrDefault(p => p.SlotId == slotId)?.Part;
}
/// <summary>How a character generated from a template looks: its rig look, the modules it wears per slot, its weapon item and tint.</summary>
public sealed record VariantLook(string? MotionSet, IReadOnlyDictionary<string, string> Modules, string? WeaponItemId, string? Tint);

/// <summary>
/// One system of "assembled asset + variations" for houses, doors, trees, mechanisms and characters.
/// A template has slots; each slot has parts with weights and tags; a part may require tags already chosen
/// (a door that fits a stone wall). A palette tints the whole result. An instance is template + seed.
/// Generation depends only on the template and the seed: FNV-1a of (template, seed, slot), as GameWorld rolls,
/// so changing one slot never reshuffles the others and the same seed gives the same look after a restart and on any machine.
/// An object instance becomes ordinary placements grouped by the instance (like a composite prefab): the game and drawing know nothing of it.
/// A character instance is shared by every character that names it (copies share one look, Р19); its weapon and clothes stay slots (Р17).
/// </summary>
internal sealed record VariationIndex(Dictionary<string, VariationInstance> Instances, Dictionary<string, VariationTemplate> Templates);

public static class Variations
{
    /// <summary>Raised when the rules of generation change: an old seed may then give another result.</summary>
    public const int GeneratorVersion = 1;

    /// <summary>Stateless roll in [0, 1).</summary>
    public static double Roll(string templateId, long seed, string key)
    {
        var hash = 14695981039346656037UL;
        void Mix(byte value) { hash ^= value; hash *= 1099511628211UL; }
        foreach (var b in System.Text.Encoding.UTF8.GetBytes(templateId)) Mix(b);
        Mix(0);
        for (var i = 0; i < 8; i++) Mix((byte)((ulong)seed >> (8 * i)));
        foreach (var b in System.Text.Encoding.UTF8.GetBytes(key)) Mix(b);
        // FNV alone mixes the last bytes weakly into the high bits: one SplitMix step spreads them.
        hash = (hash ^ hash >> 30) * 0xBF58476D1CE4E5B9UL; hash = (hash ^ hash >> 27) * 0x94D049BB133111EBUL; hash ^= hash >> 31;
        return (hash >> 11) * (1.0 / (1UL << 53));
    }

    private static T? Pick<T>(IReadOnlyList<T> items, Func<T, double> weight, double roll) where T : class
    {
        var total = items.Sum(i => Math.Max(0, weight(i)));
        if (total <= 0) return null;
        var at = roll * total;
        foreach (var item in items)
        {
            var w = Math.Max(0, weight(item));
            if (w <= 0) continue;
            at -= w;
            if (at < 0) return item;
        }
        return items.Last(i => weight(i) > 0);
    }

    public static Variant Generate(VariationTemplate template, long seed)
    {
        var tags = new HashSet<string>(StringComparer.Ordinal);
        var chosen = new List<VariantChoice>(); var problems = new List<string>();
        foreach (var slot in template.Slots)
        {
            var fitting = slot.Parts.Where(p => p.Weight > 0 && p.Requires.All(tags.Contains)).ToList();
            if (fitting.Count == 0)
            {
                if (!slot.Optional) problems.Add(slot.Parts.Any(p => p.Weight > 0) ? $"«{slot.Name}»: ни одна часть не подходит к уже выбранным." : $"«{slot.Name}»: нет частей с весом.");
                continue;
            }
            // An optional slot may stay empty: its own roll decides, with the weight of "nothing" equal to the mean part weight.
            if (slot.Optional && Roll(template.Id, seed, slot.Id + "#empty") < 1.0 / (fitting.Count + 1)) continue;
            var part = Pick(fitting, p => p.Weight, Roll(template.Id, seed, slot.Id))!;
            chosen.Add(new(slot.Id, part));
            tags.UnionWith(part.Tags);
        }
        var palette = Pick(template.Palettes, p => p.Weight, Roll(template.Id, seed, "#palette"));
        return new(template.Id, seed, chosen, palette, problems);
    }

    /// <summary>A seed for the n-th stamp of a stroke, independent of .NET's random.</summary>
    public static long SeedFor(long strokeSeed, int index) => (long)(uint)(Roll("stroke", strokeSeed, index.ToString(System.Globalization.CultureInfo.InvariantCulture)) * uint.MaxValue);

    /// <summary>Placement IDs of an instance: stable per slot, so a regenerated instance keeps its objects.</summary>
    public static string ChildId(VariationInstance instance, string slotId)
    {
        var id = instance.Id + "-" + slotId;
        return id.Length <= 100 ? id : id[..100];
    }

    /// <summary>The objects an object instance gives: one per chosen part that has a picture.</summary>
    public static List<WorldPlacement> Expand(ProjectDocument project, VariationTemplate template, VariationInstance instance)
    {
        var variant = Generate(template, instance.Seed);
        var scale = instance.Scale is > 0 and var s ? s : 1; var rotation = instance.Rotation ?? 0;
        var radians = rotation * Math.PI / 180; var cos = Math.Cos(radians); var sin = Math.Sin(radians);
        var result = new List<WorldPlacement>();
        foreach (var (slotId, part) in variant.Parts)
        {
            if (part.AssetId is null) continue;
            double x = part.X ?? 0, z = part.Z ?? 0;
            result.Add(new WorldPlacement
            {
                Id = ChildId(instance, slotId), AssetId = part.AssetId, PrefabId = part.PrefabId, SpaceId = project.Spaces[0].Id, Kind = "object", Name = part.Name,
                X = (instance.X ?? 0) + scale * (x * cos - z * sin), Z = (instance.Z ?? 0) + scale * (x * sin + z * cos),
                Width = Math.Max(.01, (part.Width ?? 1) * scale), Height = Math.Max(.01, (part.Height ?? part.Width ?? 1) * scale), Rotation = GroupEdits.NormalizeDegrees(rotation),
                Layer = part.Layer, Visible = true, Locked = false, GroupId = instance.Id, VariationInstanceId = instance.Id, Tint = variant.Palette?.Tint,
            });
        }
        return result;
    }

    /// <summary>The look of a character that names a character instance; null when it names none (or a missing one).</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ProjectDocument, VariationIndex> indexes = new();
    /// <summary>Instances and templates by ID, once per project object: a village of variants is looked up, not scanned. Projects are immutable records.</summary>
    private static VariationIndex Index(ProjectDocument project) =>
        indexes.GetValue(project, p => new(p.VariationInstances.GroupBy(i => i.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal),
            p.VariationTemplates.GroupBy(t => t.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal)));
    public static VariantLook? LookOf(ProjectDocument project, CharacterDefinition character)
    {
        if (character.VariationInstanceId is not { } id) return null;
        var index = Index(project); var (instances, templates) = (index.Instances, index.Templates);
        if (!instances.TryGetValue(id, out var instance) || !templates.TryGetValue(instance.TemplateId, out var template) || template.Kind != "character") return null;
        var variant = Generate(template, instance.Seed);
        var modules = new Dictionary<string, string>(StringComparer.Ordinal);
        string? look = null, weapon = null;
        foreach (var (slotId, part) in variant.Parts)
        {
            if (part.Look is { Length: > 0 } l) look ??= l;
            if (part.Module is { Length: > 0 } m) modules[slotId] = m;
            if (part.ItemId is { Length: > 0 } item) weapon ??= item;
        }
        return new(look, modules, weapon, variant.Palette?.Tint);
    }

    /// <summary>A character as the game sees it: what its instance gives fills what the author did not set by hand (the weapon in hand stays a slot, Р17).</summary>
    public static CharacterDefinition Apply(ProjectDocument project, CharacterDefinition character) =>
        LookOf(project, character) is { } look
            ? character with { MotionSet = look.MotionSet ?? character.MotionSet, WeaponItemId = character.WeaponItemId ?? look.WeaponItemId, Tint = character.Tint ?? look.Tint }
            : character;

    /// <summary>The project with each character's instance applied; the same object when no character names one.</summary>
    public static ProjectDocument Bake(ProjectDocument p) =>
        p.Characters.Any(c => c.VariationInstanceId is not null) ? p with { Characters = [.. p.Characters.Select(c => Apply(p, c))] } : p;

    // ---------- Authoring without JSON ----------
    private static string Slug(string text, string fallback)
    {
        var slug = new string([.. text.ToLowerInvariant().Select(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' ? c : '-')]).Trim('-');
        return slug.Length == 0 ? fallback : slug.Length > 40 ? slug[..40] : slug;
    }
    /// <summary>An object template from selected objects: each object is a slot with one part, placed around their middle. Variants are added to slots later.</summary>
    public static VariationTemplate FromSelection(IReadOnlyList<WorldPlacement> selected, string id, string name)
    {
        if (selected.Count == 0) throw new InvalidDataException("Выделите объекты для шаблона.");
        var middleX = (selected.Min(p => p.X) + selected.Max(p => p.X)) / 2; var middleZ = (selected.Min(p => p.Z) + selected.Max(p => p.Z)) / 2;
        var slots = new List<VariationSlot>();
        foreach (var (p, i) in selected.OrderBy(p => p.Layer ?? 0).ThenBy(p => p.Z).Select((p, i) => (p, i)))
        {
            var slotId = $"slot-{i + 1}";
            slots.Add(new() { Id = slotId, Name = p.Name ?? $"Деталь {i + 1}", Optional = false, Parts = [PartOf(p, "part-1", p.X - middleX, p.Z - middleZ)] });
        }
        return new() { Id = id, Name = name, Kind = "object", Revision = 1, Slots = slots, Palettes = [] };
    }
    private static VariationPart PartOf(WorldPlacement p, string id, double x, double z) =>
        new() { Id = id, Name = p.Name ?? p.AssetId, Weight = 1, AssetId = p.AssetId, PrefabId = p.PrefabId, X = Math.Round(x, 3), Z = Math.Round(z, 3), Width = p.Width, Height = p.Height, Layer = p.Layer };
    /// <summary>One more variant for a slot from an object on the map: it stands where the slot's first part stands, with its own size.</summary>
    public static VariationTemplate AddPart(VariationTemplate template, string slotId, WorldPlacement placement)
    {
        if (template.Slots.FirstOrDefault(s => s.Id == slotId) is not { } slot) throw new InvalidDataException("Слот не найден.");
        var first = slot.Parts.FirstOrDefault();
        var id = Enumerable.Range(1, 1000).Select(n => "part-" + n).First(n => slot.Parts.All(p => p.Id != n));
        var part = PartOf(placement, id, first?.X ?? 0, first?.Z ?? 0) with { Layer = first?.Layer ?? placement.Layer };
        return template with { Slots = [.. template.Slots.Select(s => s.Id == slotId ? s with { Parts = [.. s.Parts, part] } : s)] };
    }
    /// <summary>A new empty slot with a free ID.</summary>
    public static VariationTemplate AddSlot(VariationTemplate template, string name, string? wanted = null)
    {
        var id = wanted is { Length: > 0 } && template.Slots.All(s => s.Id != wanted) ? wanted : Enumerable.Range(1, 1000).Select(n => Slug(name, "slot") + (n == 1 ? "" : "-" + n)).First(n => template.Slots.All(s => s.Id != n));
        return template with { Slots = [.. template.Slots, new() { Id = id, Name = name, Optional = false, Parts = [] }] };
    }
    /// <summary>Tags typed by the author as "камень, дерево".</summary>
    public static List<string> Tags(string text) => [.. text.Split(',', ';').Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.Ordinal).Take(32)];
    /// <summary>A seed nobody typed: the next variant for the "другой вариант" button.</summary>
    public static long NextSeed(long seed) => (long)(uint)(Roll("next", seed, "") * uint.MaxValue);

    // ---------- Commands ----------
    public static ProjectDocument Upsert(ProjectDocument p, VariationTemplate template)
    {
        var old = p.VariationTemplates.FirstOrDefault(t => t.Id == template.Id);
        if (old is not null && old.Kind != template.Kind && p.VariationInstances.Any(i => i.TemplateId == template.Id)) throw new InvalidDataException("Вид шаблона нельзя сменить, пока на карте есть его экземпляры.");
        var next = template with { Revision = old is null ? Math.Max(1, template.Revision) : old.Revision + 1 };
        var placements = p.Placements;
        // Instances on the map follow the template; objects moved by hand keep their place, the rest is regenerated.
        if (next.Kind == "object" && old is not null)
        {
            var instances = p.VariationInstances.Where(i => i.TemplateId == template.Id).ToDictionary(i => i.Id, StringComparer.Ordinal);
            if (instances.Count > 0)
            {
                var probe = p with { VariationTemplates = [.. p.VariationTemplates.Where(t => t.Id != template.Id), next] };
                var byInstance = instances.Values.ToDictionary(i => i.Id, i => (Old: Expand(p, old, i).ToDictionary(o => o.Id), New: Expand(probe, next, i)), StringComparer.Ordinal);
                var kept = new List<WorldPlacement>();
                foreach (var placement in placements)
                {
                    if (placement.VariationInstanceId is not { } owner || !byInstance.TryGetValue(owner, out var pair)) { kept.Add(placement); continue; }
                    // A child still as generated is replaced; one changed by hand stays as the author left it.
                    if (pair.Old.TryGetValue(placement.Id, out var was) && CompositePrefabs.OverridesOf(placement, was).Count == 0 && placement.Tint == was.Tint) continue;
                    kept.Add(placement);
                }
                var ids = kept.Select(k => k.Id).ToHashSet(StringComparer.Ordinal);
                kept.AddRange(byInstance.Values.SelectMany(v => v.New).Where(n => !ids.Contains(n.Id)));
                placements = kept;
            }
        }
        return p with { VariationTemplates = [.. p.VariationTemplates.Where(t => t.Id != template.Id), next], Placements = placements };
    }
    public static ProjectDocument Remove(ProjectDocument p, string id)
    {
        if (p.VariationTemplates.All(t => t.Id != id)) throw new InvalidDataException("Шаблон вариаций не найден.");
        var used = p.VariationInstances.Count(i => i.TemplateId == id);
        if (used > 0) throw new InvalidDataException($"Экземпляров шаблона: {used}. Сначала отсоедините их.");
        return p with { VariationTemplates = [.. p.VariationTemplates.Where(t => t.Id != id)] };
    }
    public static ProjectDocument Place(ProjectDocument p, VariationInstance instance)
    {
        if (p.VariationTemplates.FirstOrDefault(t => t.Id == instance.TemplateId) is not { } template) throw new InvalidDataException("Шаблон вариаций не найден.");
        if (p.VariationInstances.Any(i => i.Id == instance.Id)) throw new InvalidDataException("Такой экземпляр уже есть.");
        var placed = instance with { GeneratorVersion = GeneratorVersion };
        var children = template.Kind == "object" ? Expand(p, template, placed) : [];
        if (template.Kind == "object" && children.Count == 0) throw new InvalidDataException($"«{template.Name}» с этим семенем не даёт ни одной картинки.");
        return p with { VariationInstances = [.. p.VariationInstances, placed], Placements = [.. p.Placements, .. children] };
    }
    /// <summary>Another seed or place for an instance: its objects are generated anew, the template stays.</summary>
    public static ProjectDocument SetInstance(ProjectDocument p, VariationInstance instance)
    {
        if (p.VariationInstances.FirstOrDefault(i => i.Id == instance.Id) is not { } old) throw new InvalidDataException("Экземпляр не найден.");
        if (old.TemplateId != instance.TemplateId) throw new InvalidDataException("Экземпляр не меняет шаблон.");
        var template = p.VariationTemplates.Single(t => t.Id == instance.TemplateId);
        var next = instance with { GeneratorVersion = GeneratorVersion };
        var children = template.Kind == "object" ? Expand(p, template, next) : [];
        if (template.Kind == "object" && children.Count == 0) throw new InvalidDataException($"«{template.Name}» с этим семенем не даёт ни одной картинки.");
        return p with { VariationInstances = [.. p.VariationInstances.Select(i => i.Id == instance.Id ? next : i)], Placements = [.. p.Placements.Where(o => o.VariationInstanceId != instance.Id), .. children] };
    }
    /// <summary>Objects stay where they are and become free; characters keep the look they had, written into them.</summary>
    public static ProjectDocument Detach(ProjectDocument p, string instanceId)
    {
        if (p.VariationInstances.All(i => i.Id != instanceId)) throw new InvalidDataException("Экземпляр не найден.");
        var characters = p.Characters.Select(c => c.VariationInstanceId == instanceId ? Apply(p, c) with { VariationInstanceId = null } : c).ToList();
        return p with
        {
            VariationInstances = [.. p.VariationInstances.Where(i => i.Id != instanceId)], Characters = characters,
            Placements = [.. p.Placements.Select(o => o.VariationInstanceId == instanceId ? o with { VariationInstanceId = null, GroupId = null } : o)],
        };
    }

    public static void Validate(ProjectDocument p)
    {
        if (p.VariationTemplates.Count == 0 && p.VariationInstances.Count == 0 && p.Characters.All(c => c.VariationInstanceId is null)) return;
        var assets = p.Assets.Select(a => a.Id).ToHashSet(StringComparer.Ordinal); var prefabs = p.Prefabs.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        if (p.VariationTemplates.Select(t => t.Id).Distinct(StringComparer.Ordinal).Count() != p.VariationTemplates.Count) throw new InvalidDataException("Повторяющийся ID шаблона вариаций.");
        foreach (var t in p.VariationTemplates)
        {
            if (string.IsNullOrWhiteSpace(t.Name)) throw new InvalidDataException("Введите название шаблона вариаций.");
            if (t.Slots.Select(s => s.Id).Distinct(StringComparer.Ordinal).Count() != t.Slots.Count) throw new InvalidDataException($"«{t.Name}»: повторяющийся слот.");
            foreach (var slot in t.Slots)
            {
                if (slot.Parts.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != slot.Parts.Count) throw new InvalidDataException($"«{t.Name}» · «{slot.Name}»: повторяющаяся часть.");
                foreach (var part in slot.Parts)
                {
                    if (!double.IsFinite(part.Weight) || part.Weight < 0) throw new InvalidDataException($"«{t.Name}» · «{part.Name}»: вес не может быть отрицательным.");
                    if (t.Kind == "object" && (part.AssetId is null || !assets.Contains(part.AssetId) || part.PrefabId is { } prefab && !prefabs.Contains(prefab)))
                        throw new InvalidDataException($"«{t.Name}» · «{part.Name}»: часть ссылается на отсутствующую картинку.");
                    if (t.Kind == "character" && part.Look is null && part.Module is null && part.ItemId is null) throw new InvalidDataException($"«{t.Name}» · «{part.Name}»: укажите образ, модуль или предмет.");
                    if (part.ItemId is { } item && p.Items.All(i => i.Id != item)) throw new InvalidDataException($"«{t.Name}» · «{part.Name}»: предмет {item} не найден.");
                }
            }
        }
        if (p.VariationInstances.Select(i => i.Id).Distinct(StringComparer.Ordinal).Count() != p.VariationInstances.Count) throw new InvalidDataException("Повторяющийся ID экземпляра вариаций.");
        var templates = p.VariationTemplates.ToDictionary(t => t.Id, StringComparer.Ordinal);
        foreach (var i in p.VariationInstances) if (!templates.ContainsKey(i.TemplateId)) throw new InvalidDataException("Экземпляр ссылается на отсутствующий шаблон вариаций.");
        var instances = p.VariationInstances.ToDictionary(i => i.Id, StringComparer.Ordinal);
        foreach (var o in p.Placements) if (o.VariationInstanceId is { } id && !instances.ContainsKey(id)) throw new InvalidDataException("Объект ссылается на отсутствующий экземпляр вариаций.");
        foreach (var c in p.Characters)
            if (c.VariationInstanceId is { } id && (!instances.TryGetValue(id, out var inst) || templates[inst.TemplateId].Kind != "character")) throw new InvalidDataException($"Персонаж «{c.Name}» ссылается на отсутствующий экземпляр вариаций персонажа.");
    }
}
