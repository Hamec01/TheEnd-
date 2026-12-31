using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

/// <summary>The author's parts of the continent: shared borders, and what an open part lets change.</summary>
static class RegionChecks
{
    public static void Run(Action<bool, string> check)
    {
        static WorldPoint P(double x, double z) => new() { X = x, Z = z };
        MapRegion west = new() { Id = "west", Name = "Запад", Points = [P(0, 0), P(50, 0), P(50, 100), P(0, 100)] }, east = new() { Id = "east", Name = "Восток", Points = [P(50, 0), P(100, 0), P(100, 100), P(50, 100)] },
            top = new() { Id = "top", Name = "Верх", ParentId = "east", Points = [P(50, 0), P(100, 0), P(75, 50)] }; List<MapRegion> all = [west, east, top];
        check(MapRegions.Contains(west, 20, 20) && !MapRegions.Contains(west, 60, 20) && MapRegions.Contains(top, 75, 20) && !MapRegions.Contains(top, 55, 40), "Области: точка внутри и снаружи");
        var moved = MapRegions.MovePoint(all, P(50, 0), P(40, 5)); check(moved.All(r => r.Points.Exists(p => p.X == 40 && p.Z == 5) && !r.Points.Exists(p => p.X == 50 && p.Z == 0)), "Области: общая точка едет у всех соседей и у части внутри");
        var split = MapRegions.SplitEdge(all, P(50, 0), P(50, 100), P(50, 60)); check(split[0].Points.Count == 5 && split[1].Points.Count == 5 && split[2].Points.Count == 3 && split[0].Points[2].Z == 60, "Области: новая точка на границе появляется у обоих соседей");
        check(MapRegions.RemovePoint(split, P(50, 60)) is { } back && back[0].Points.Count == 4 && back[1].Points.Count == 4 && MapRegions.RemovePoint(split, P(75, 50)) is null, "Области: лишняя точка убирается, у треугольника — нет");
        check(MapRegions.RemovePoint(split, P(50, 0)) is null, "Области: место, где сходятся границы, не убрать");

        var root = Path.Combine(Path.GetTempPath(), "theend-regions-" + Guid.NewGuid().ToString("N"));
        try
        {
            var repo = new ProjectRepository(root); var now = repo.Create(new() { Name = "Области", Width = 100, Depth = 100 }).Project; var n = 0;
            EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };
            bool Send(params EditOperation[] ops) { var r = repo.Apply(new() { ProtocolVersion = 1, CommandId = "c-" + n++, ProjectId = now.Id, ExpectedRevision = now.Revision, Type = "editor.batch", Operations = [.. ops] }); now = r.Snapshot.Project; return r.Result.Accepted; }
            var hash = PackageSessions.PackageHash(now);
            check(Send(Op("mapRegions.set") with { MapRegions = new() { Regions = all } }) && new ProjectRepository(root).Open(now.Id).Project.MapRegions.Count == 3, "Области: лежат в проекте и открываются снова");
            check(PackageSessions.PackageHash(now with { Revision = 0 }) == hash || PackageSessions.PackageHash(now) == PackageSessions.PackageHash(now with { MapRegions = [] }), "Области: игра о них не знает");
            check(!Send(Op("mapRegions.set") with { MapRegions = new() { Regions = [west with { ParentId = "нет" }] } }) && !Send(Op("mapRegions.set") with { MapRegions = new() { Regions = [west with { ParentId = "east" }, east with { ParentId = "west" }] } }) && now.MapRegions.Count == 3, "Области: чужой родитель и круг отклонены");
            var picture = repo.ImportMarker(now.Id, TheEnd.Runtime.Gameplay.MarkerArt.Kinds.First());
            WorldPlacement At(string id, double x, double z) => new() { Id = id, SpaceId = now.Spaces[0].Id, AssetId = picture.Id, X = x, Z = z, Width = 1, Height = 1, Rotation = 0 };
            check(Send(Op("object.place") with { Placement = At("w", 20, 20) }, Op("object.place") with { Placement = At("e", 80, 80) }), "Области: вещи для проверки стоят");
            string? No(params EditOperation[] ops) => MapRegions.Refusal(now, west, ops);
            check(No(Op("object.transform") with { Placement = At("w", 30, 30) }) is null && No(Op("object.transform") with { Placement = At("w", 80, 30) }) is not null, "Области: внутри двигать можно, вынести наружу — нет");
            check(No(Op("object.transform") with { Placement = At("e", 20, 30) }) is not null && No(Op("object.remove") with { PlacementId = "e" }) is not null && No(Op("object.remove") with { PlacementId = "w" }) is null, "Области: чужое не втащить и не удалить");
            check(No(Op("object.place") with { Placement = At("n", 10, 10) }, Op("object.place") with { Placement = At("m", 90, 10) }) is not null, "Области: пачка, где хоть одно снаружи, отклонена целиком");
            TerrainStroke Line(string id, params WorldPoint[] points) => new() { Id = id, SpaceId = now.Spaces[0].Id, Material = "road", Radius = 2, Points = [.. points], Passability = "road", SpeedMultiplier = 1.25 };
            check(No(Op("terrain.paint") with { TerrainStroke = Line("a", P(5, 5), P(40, 40)) }) is null && No(Op("terrain.paint") with { TerrainStroke = Line("b", P(5, 5), P(60, 40)) }) is not null, "Области: мазок — только внутри");
            check(No(Op("world.resize") with { Width = 50, Depth = 50 }) is not null && No(Op("project.rename") with { Name = "Другое" }) is null, "Области: весь материк из области не изменить");
            HabitatDefinition Range(params CellRun[] runs) => new() { Id = "h", Name = "Стая", Range = [.. runs], Den = [], Members = [] }; CellRun wide = new() { Z = 10, From = 20, To = 30 };
            var wild = now with { Habitats = [Range(wide)] };
            check(MapRegions.Refusal(wild, west, [Op("habitat.upsert") with { Habitat = Range(wide with { From = 15 }) }]) is null && MapRegions.Refusal(wild, west, [Op("habitat.upsert") with { Habitat = Range(wide with { To = 35 }) }]) is not null, "Области: ареал через границу правится только со своей стороны");
            var was = now; Send(Op("object.transform") with { Placement = At("e", 85, 80) }); check(MapRegions.OutsideDiffers(was, now, west) && !MapRegions.OutsideDiffers(was, now, east), "Области: отмена чужой правки заметна");
            // A room stands beyond the map; it belongs where its house is.
            var room = Rooms.New(now, "Дом", "house", 14, 10); var house = At("w", 20, 20) with { Overrides = new() { Door = new() { Locked = false, RoomId = room.Id } } };
            check(Send(Op("room.upsert") with { Room = room }, Op("object.transform") with { Placement = house }), "Области: дом с комнатой"); double cx = room.X + 5, cz = room.Z + 5;
            check(MapRegions.Holds(now, west, cx, cz) && !MapRegions.Holds(now, east, cx, cz) && No(Op("object.place") with { Placement = At("bed", cx, cz) }) is null && MapRegions.Refusal(now, east, [Op("object.place") with { Placement = At("bed", cx, cz) }]) is not null, "Области: комната относится к области своего дома");
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) { } }
    }
}
