using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>Tel'faren and Artalon: the houses are in the library with doors and lights, every thing has a picture and a recipe, every person a look.</summary>
static class SouthernChecks
{
    public static void Run(Action<bool, string> check, ProjectDocument empty)
    {
        var library = new ComposerPackLibrary(ComposerPackLibrary.DefaultRoot()); var houses = library.Index().Entries.Where(e => e.Pack == SouthernKit.Pack).ToList();
        check(houses.Count >= 5 && houses.All(h => h.Category == "building" && h.WorldWidth is > 5 and < 25), $"south: the houses are in the library ({string.Join(", ", houses.Select(h => $"{h.Name} {h.WorldWidth:0.0} m"))})");
        check(houses.All(h => Doors.Known(h.Id) is not null && NightLights.Of(h.Id).Count > 0), "south: every house has a door and shines at night");
        if (library.Rig is not { } rig) { check(false, "south: the chibi pack is read"); return; }
        var things = SouthernKit.Things.ToList(); var materials = ItemCatalogue.Materials.ToDictionary(m => m.Id);
        var blind = things.Where(t => !rig.Modules.TryGetValue(t.VisualModuleId!, out var m) || m.Slot != t.Slot switch { "head" => "token_headgear", "body" => "token_torso", _ => "token_main" }).Select(t => t.Id).ToList();
        check(things.Count == 32 && things.Select(t => t.Id).Distinct().Count() == 32 && things.Select(t => t.VisualModuleId).Distinct().Count() == 32 && blind.Count == 0, $"south: 32 things, each with its own picture on the character {string.Join(", ", blind)}");
        var strange = things.SelectMany(t => t.Composition!.Parts).Where(p => !materials.ContainsKey(p.MaterialId)).Select(p => p.MaterialId).Distinct().ToList();
        check(strange.Count == 0 && things.All(t => !InventoryRules.LacksRecipe(t)), $"south: every thing is made of known materials {string.Join(", ", strange)}");
        var weights = things.ToDictionary(t => t.Id, t => InventoryRules.MassOf(t, id => materials.GetValueOrDefault(id)) / 1000d);
        check(SouthernKit.Weapons.All(t => weights[t.Id] is > .2 and < 8) && SouthernKit.Armour.All(t => weights[t.Id] is > 3 and < 30) && SouthernKit.Clothes.Concat(SouthernKit.Headgear).All(t => weights[t.Id] is > .1 and < 8), $"south: weights are believable: {string.Join(", ", weights.Select(w => $"{w.Key} {w.Value:0.0}"))}");
        check(SouthernKit.Weapons.Where(t => t.TwoHanded == true).All(t => rig.Modules[t.VisualModuleId!].TwoHanded), $"south: two-handed weapons are held with both hands ({string.Join(", ", SouthernKit.Weapons.Select(t => $"{t.Id}:{rig.Modules[t.VisualModuleId!].TwoHanded}/{rig.Modules[t.VisualModuleId!].WeaponClip}"))})");
        var people = SouthernKit.Villagers.Select(v => v.Look).Concat(SouthernKit.Soldiers().Select(s => s.MotionSet!)).Distinct().ToList(); var faceless = people.Where(l => !rig.Looks.ContainsKey(l["look:".Length..])).ToList();
        check(people.Count == 12 && faceless.Count == 0, $"south: twelve people have looks {string.Join(", ", faceless)}");
        var walk = rig.Clip("adult", "walk")!; var bodies = people.Select(l => rig.Compose(l["look:".Length..], null, walk, 3).Select(q => q.Module).ToList()).ToList();
        check(bodies.All(b => b.Contains("head") && b.Any(m => m.StartsWith("telfaren_clothes", StringComparison.Ordinal) || m.StartsWith("artalon_armor", StringComparison.Ordinal))), $"south: each of them walks dressed and with a head ({string.Join(" ", bodies[0])})");
        // Added to a project once, whole and undamaged; the second time there is nothing to add, and the author's own changes stay.
        var (items, soldiers) = SouthernKit.Missing(empty); var full = empty with { Items = [.. empty.Items, .. items], Characters = [.. empty.Characters, .. soldiers] };
        full = SouthernKit.Villagers.Aggregate(full, (p, v) => p with { Characters = [.. p.Characters, SouthernKit.Villager(p, v)] }); string? broken = null; try { ProjectRepository.Validate(full); } catch (Exception e) { broken = e.Message; }
        var again = SouthernKit.Missing(full); check(broken is null && items.Count(i => i.Kind != "material") == 32 && soldiers.Count == 3 && again.Items.Count == 0 && again.People.Count == 0, $"south: added once, the project stays valid {broken}");
    }
}
