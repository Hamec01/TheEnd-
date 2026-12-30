// mk <projects root> <ops.json> <expected revision> [update]: puts the quest into the map in one step; with "update" the quest is there already and what the list names is put anew
using System.Text.Json.Nodes; using TheEnd.Contracts.Foundation; using TheEnd.Runtime.Foundation; using TheEnd.Runtime.Gameplay; using TheEnd.Runtime.Library;
Console.OutputEncoding = System.Text.Encoding.UTF8; const string Id = "project-51f4b15386064edea74ba5ce84a329f1"; var repo = new ProjectRepository(args[0]); var p = repo.Open(Id).Project; var was = p; Console.WriteLine($"revision {p.Revision}; placements {p.Placements.Count}, strokes {p.TerrainStrokes.Count}");
string Said(string name, string usual) => Array.IndexOf(args, name) is >= 0 and var at ? args[at + 1] : usual; var quest = Said("--quest", "quest_marta_na_vydachu"); var own = Said("--own", "object-marta-in-");
var update = args.Contains("update"); if (p.Revision != long.Parse(args[2]) || p.Quests.Any(q => q.Id == quest) != update) { Console.WriteLine("not the expected world, stop"); return; }
EditOperation Op(string t) => new() { Type = t, Name = null, Width = null, Depth = null, AssetId = null };
var marker = p.Placements.First(x => x.Kind == "npc").AssetId; var library = new ComposerPackLibrary(ComposerPackLibrary.DefaultRoot()); var ops = new List<EditOperation>(); var known = p.Prefabs.ToDictionary(f => f.Id); var made = new HashSet<string>();
if (update)
{
    var named = JsonNode.Parse(File.ReadAllText(args[1]))!.AsArray().Select(n => (string?)n!["id"] ?? (string?)n["placement"]?["id"]).ToHashSet();
    foreach (var gone in p.Placements.Where(x => named.Contains(x.Id) || x.Id.StartsWith(own, StringComparison.Ordinal))) ops.Add(Op("object.remove") with { PlacementId = gone.Id });
    foreach (var gone in p.TerrainStrokes.Where(x => named.Contains(x.Id))) ops.Add(Op("terrain.remove") with { TerrainStrokeId = gone.Id });
}
foreach (var node in JsonNode.Parse(File.ReadAllText(args[1]))!.AsArray().Select(n => n!.AsObject()))
{
    var type = (string)node["type"]!;
    if (type == "@stroke") { ops.Add(Op("terrain.paint") with { TerrainStroke = TerrainMaterials.Stroke((string)node["id"]!, "world-main", (string)node["material"]!, (double)node["radius"]!, node["points"]!.AsArray().Select(q => new WorldPoint { X = (double)q![0]!, Z = (double)q[1]! })) }); continue; }
    if (type == "@habitat")
    {
        var lair = p.Habitats.First(q => q.Id == (string)node["id"]!); long dz = (long)node["z"]! - lair.Range[0].Z, dx = (long)node["x"]! - lair.Range[0].From; if (dz == 0 && dx == 0) continue;
        ops.Add(Op("habitat.upsert") with { Habitat = lair with { Range = [.. lair.Range.Select(q => q with { Z = q.Z + dz, From = q.From + dx, To = q.To + dx })], Den = [.. lair.Den.Select(q => q with { Z = q.Z + dz, From = q.From + dx, To = q.To + dx })] } }); continue;
    }
    if (type != "@lib") { node["name"] ??= null; foreach (var k in new[] { "name", "width", "depth", "assetId" }) if (!node.ContainsKey(k)) node[k] = null; ops.Add(ContractJson.Read<EditOperation>(node.ToJsonString().Replace("@marker", marker))); continue; }
    var source = library.Find((string)node["lib"]!); var e = source.Entry; var prefab = "prefab-lib-" + e.Id; var w = (double?)node["w"] ?? e.WorldWidth; var h = w * (e.Height ?? e.WorldWidth * e.Aspect) / e.WorldWidth; string asset;
    if (known.TryGetValue(prefab, out var old) && (e.Pack != ComposerPackLibrary.QuestPack || !made.Add(prefab + "!") )) asset = old.Components.Graphics!.AssetId!;
    else
    {
        made.Add(prefab + "!"); var bytes = File.ReadAllBytes(source.File); var cut = Path.Combine(Path.GetTempPath(), "x", e.Id + ".png"); System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("python", ["-c", "import sys;from PIL import Image;f,o,x,y,w,h=sys.argv[1:];i=Image.open(f).convert('RGBA').crop((int(x),int(y),int(x)+int(w),int(y)+int(h)));i.thumbnail((1024,1024),Image.LANCZOS);i.save(o)", source.File, cut, $"{source.X}", $"{source.Y}", $"{source.Width}", $"{source.Height}"]))!.WaitForExit(); bytes = File.ReadAllBytes(cut);
        asset = repo.ImportLibraryStill(Id, bytes).Id; var def = new PrefabDefinition { Id = prefab, Name = e.Name, Kind = "object", Components = new() { Graphics = new() { AssetId = asset, DefaultClip = "", Autoplay = false }, Physics = ComposerPackLibrary.FootprintFor(e, w) } }; known[prefab] = def; ops.Add(Op("prefab.upsert") with { Prefab = def });
    }
    var z = (double)node["z"]!; if ((bool)node["bottom"]!) z -= h / 2;
    ops.Add(Op("object.place") with { Placement = new() { Id = (string)node["id"]!, AssetId = asset, PrefabId = prefab, SpaceId = "world-main", X = Math.Round((double)node["x"]!, 3), Z = Math.Round(z, 3), Width = w, Height = h, Rotation = 0, Kind = "object", Name = (string?)node["name"] ?? e.Name, Layer = (long)node["layer"]!, Visible = true, Locked = false, FlipX = (bool)node["flip"]! ? true : null, Overrides = node["holds"] is JsonArray { Count: > 0 } holds ? new() { Contents = ContractJson.Read<PouchComponent>("{\"items\":" + holds.ToJsonString() + "}") } : (string?)node["door"] is { } room ? new() { Door = new() { Locked = false, RoomId = room } } : null } });
}
var r = repo.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-marta-" + Guid.NewGuid().ToString("N"), ProjectId = Id, ExpectedRevision = p.Revision, Type = "editor.batch", Operations = ops }); Console.WriteLine($"accepted {r.Result.Accepted} {ContractJson.Write(r.Result)[..Math.Min(400, ContractJson.Write(r.Result).Length)]}"); p = repo.Open(Id).Project;
string J<T>(IEnumerable<T> v) => ContractJson.Write(v.ToList()); Console.WriteLine($"now {p.Revision}; placements {p.Placements.Count}, strokes {p.TerrainStrokes.Count}, people {p.Characters.Count}, scenes {p.Scenes.Count}; old things unchanged: " + (J(was.Placements) == J(p.Placements.Take(was.Placements.Count)) && J(was.TerrainStrokes) == J(p.TerrainStrokes.Take(was.TerrainStrokes.Count)) && J(was.Characters) == J(p.Characters.Take(was.Characters.Count)) && J(was.Items) == J(p.Items.Take(was.Items.Count)) && J(was.Quests) == J(p.Quests.Take(was.Quests.Count))));
var seen = GameplayRules.Diagnose(was); var now = GameplayRules.Diagnose(p); foreach (var d in now.Errors.Concat(now.Warnings).Where(d => !seen.Errors.Concat(seen.Warnings).Any(o => o.Path == d.Path && o.Message == d.Message))) Console.WriteLine($"{d.Path}: {d.Message}");
