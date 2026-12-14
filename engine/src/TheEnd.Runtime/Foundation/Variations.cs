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
    public static VariantLook? LookOf(ProjectDocument project, CharacterDefinition character)
    {
        if (character.VariationInstanceId is not { } id || project.VariationInstances.FirstOrDefault(i => i.Id == id) is not { } instance
            || project.VariationTemplates.FirstOrDefault(t => t.Id == instance.TemplateId) is not { Kind: "character" } template) return null;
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
