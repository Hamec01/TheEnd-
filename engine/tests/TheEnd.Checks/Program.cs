using TheEnd.Contracts;
using TheEnd.Runtime;

if (args is ["--determinism-hash"]) { Console.Write(WorldPartitionChecks.DeterminismHash()); return; }
// Only the forests and mountains, in seconds: for work on the brushes. The whole run is still the one that counts.
if (args is ["--shop"]) { void Say(bool ok, string name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name); ShopChecks.Run(Say); MeleeChecks.Run(Say); ArrowChecks.Run(Say); TacticsChecks.Run(Say); return; }
if (args is ["--steps"]) { void Say(bool ok, string name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name); StepsChecks.Run(Say); SensesChecks.Run(Say); return; }
if (args is ["--things"]) { ThingsChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--fields"]) { HouseChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); FieldChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); TheftChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--south"]) { SouthernChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name), TheftChecks.World() with { Items = [], Assets = [], Placements = [], Habitats = [], Characters = [.. TheftChecks.World().Characters.Where(c => c.Role != "trader")] }); return; }
if (args is ["--audio"]) { var failed = false; void AudioCheck(bool ok, string name) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); failed |= !ok; } AudioChecks.Run(AudioCheck); SceneAudioChecks.Run(AudioCheck); BookAudioChecks.Run(AudioCheck); Environment.ExitCode = failed ? 1 : 0; return; }
if (args is ["--quick"]) { QuickChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--talk"]) { TalkChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--potions"]) { PotionChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--bones"]) { BonesChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--slam"]) { SlamChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--water"]) { WaterChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--labour"]) { LabourChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--horse"]) { HorseChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--stores"]) { StoreChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--market"]) { MarketChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--tales"]) { TaleChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--theft"]) { TheftChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--village"]) { LivingVillageChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--beasts"]) { BeastChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--doors"]) { DoorChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name), (_, _) => { }); return; }
if (args is ["--castle"]) { CastleChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--walls", ..]) { WallChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name), args.ElementAtOrDefault(1)); return; }
if (args is ["--arena"]) { ArenaChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--blows"]) { SkillBlowChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--paths"]) { PathChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--forge"]) { ForgeChecks.Table(); return; }
if (args is ["--bag"]) { void Say(bool ok, string name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name); InventoryWorldChecks.Run(Say); HeroChecks.Run(Say); ShopChecks.Run(Say); return; }
if (args is ["--land"]) { void Tell(bool ok, string name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name); ReliefChecks.Run(Tell); LedgeChecks.Run(Tell); TerrainChecks.Run(Tell); MotionChecks.Run(Tell); return; }
if (args is ["--covers"]) { void Say(bool ok, string name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name); MountainBrushChecks.Run(Say); CoverChecks.Run(Say); return; }
if (args is ["--air"]) { AirChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--saving"]) { SavingChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--regions"]) { RegionChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--climb"]) { ClimbChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
if (args is ["--pass"]) { PassChecks.Run((ok, name) => Console.WriteLine((ok ? "PASS " : "FAIL ") + name)); return; }
var checks = 0;
void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; Console.WriteLine($"PASS {message}"); }
void Reject(Action action, string message)
{
    try { action(); } catch (Exception e) when (e is InvalidDataException or System.Text.Json.JsonException) { Check(true, message); return; }
    throw new Exception($"Expected rejection: {message}");
}
var demo = SceneFiles.CreateDemo();
Check(SceneValidation.Validate(demo).Count == 0, "demo scene valid");
Check(SceneValidation.Validate(SceneFiles.CreateEmpty()).Count == 0, "blank scene valid");
var roundTrip = SceneFiles.Deserialize(SceneFiles.Serialize(demo));
Check(SceneFiles.Serialize(roundTrip) == SceneFiles.Serialize(demo), "all scene data survives JSON round trip");
Reject(() => SceneFiles.Deserialize(SceneFiles.Serialize(demo).Replace("\"schemaVersion\": 2", "\"schemaVersion\": 99")), "unsupported version rejected");
Reject(() => SceneFiles.Deserialize(SceneFiles.Serialize(demo).Replace("\"grass\"", "\"lava\"")), "unknown terrain rejected");
Reject(() => SceneFiles.Deserialize(SceneFiles.Serialize(demo).Replace("\"props\": [", "\"typo\": 1, \"props\": [")), "unknown fields rejected");
Reject(() => SceneFiles.Deserialize(SceneFiles.Serialize(demo).Replace("\"schemaVersion\": 2,", "")), "missing version rejected");
Reject(() => SceneFiles.Deserialize(SceneFiles.Serialize(demo).Replace("\"x\": 7.5,", "")), "missing coordinate rejected");
Reject(() => SceneFiles.Deserialize(SceneFiles.Serialize(demo).Replace("\"width\": 32", "\"width\": 31")), "terrain size mismatch rejected");
Reject(() => SceneFiles.Deserialize(SceneFiles.Serialize(demo).Replace("\"props\": [", "\"props\": [null,")), "null prop rejected without crash");
var broken = SceneFiles.Copy(demo); broken.Spawn = new(1, 1);
Check(SceneValidation.Validate(broken).Any(p => p.Code == "spawn-blocked"), "water spawn blocked");
broken = SceneFiles.Copy(demo); broken.Props.Add(broken.Props[0]);
Check(SceneValidation.Validate(broken).Any(p => p.Code == "prop-id"), "duplicate IDs rejected");
broken = SceneFiles.Copy(demo); broken.Spawn = new(double.NaN, 0);
Check(SceneValidation.Validate(broken).Any(p => p.Code == "spawn-bounds"), "nonfinite coordinates rejected");
Check(!WorldRules.CanStand(demo, new(-.1, 12)), "world bounds block movement");
Check(!WorldRules.CanStand(demo, demo.Props[0].Position), "props block movement");
Check(!WorldRules.CanStand(demo, new(19.5, 4.5)), "river blocks movement");
Check(WorldRules.CanStand(demo, new(19.5, 11.5)), "land crossing remains walkable");
var playCopy = SceneFiles.Copy(demo); playCopy.Terrain[0] = TerrainKind.Grass; playCopy.Props.Clear();
Check(demo.Terrain[0] == TerrainKind.Sea && demo.Props.Count > 0, "play snapshot isolated from authoring scene");
var runtime = new WorldRuntime(demo);
for (var i = 0; i < 200; i++) runtime.Move(-1, 0, .016);
Check(runtime.Player.X >= 4 && WorldRules.CanStand(demo, runtime.Player), "movement cannot enter sea");
runtime = new WorldRuntime(demo); var before = runtime.Player;
runtime.Move(1, 1, .1);
Check(Math.Abs(Math.Sqrt(Math.Pow(runtime.Player.X - before.X, 2) + Math.Pow(runtime.Player.Z - before.Z, 2)) - .4) < 1e-8, "diagonal movement normalized");
before = runtime.Player; runtime.Move(double.NaN, 0, 1);
Check(runtime.Player == before, "invalid input cannot corrupt player position");
var tempDir = Path.Combine(Path.GetTempPath(), "theend-check-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(tempDir);
var path = Path.Combine(tempDir, "map.world.json");
try
{
    SceneFiles.Save(path, demo);
    var original = File.ReadAllText(path);
    Reject(() => SceneFiles.Save(path, broken), "invalid save rejected");
    Check(File.ReadAllText(path) == original, "failed save preserves existing scene");
    Check(Directory.GetFiles(tempDir).Length == 1, "no temporary save files left");
    if (args.Length == 2 && args[0] == "--write-demo") SceneFiles.Save(args[1], demo);
}
finally { File.Delete(path); Directory.Delete(tempDir); }
// "--part 2/3" runs every third suite: three windows at once finish sooner than one. Together the parts are the whole run.
var part = args is ["--part", var asked] ? asked.Split('/').Select(int.Parse).ToArray() : [1, 1];
Action[] suites =
[
    () => NavigationChecks.Run(Check, Reject),
    () => FoundationChecks.Run(Check, Reject),
    () => AssetChecks.Run(Check),
    () => WorldLoadChecks.Run(Check),
    () => EquipmentChecks.Run(Check),
    () => VillageChecks.Run(Check, Reject),
    () => InventoryChecks.Run(Check, Reject),
    () => ShopChecks.Run(Check), () => HeroChecks.Run(Check), () => InventoryWorldChecks.Run(Check), () => PathChecks.Run(Check), () => WallChecks.Run(Check), () => CastleChecks.Run(Check),
    () => MeleeChecks.Run(Check), () => ArrowChecks.Run(Check), () => TacticsChecks.Run(Check),
    () => DoorChecks.Run(Check, Reject),
    () => OrderChecks.Run(Check),
    () => NpcVisualChecks.Run(Check, Reject),
    () => SceneAuthoringChecks.Run(Check, Reject),
    () => LibraryChecks.Run(Check),
    () => GameplayChecks.Run(Check, Reject),
    () => SkillChecks.Run(Check), () => SkillBlowChecks.Run(Check), () => ArenaChecks.Run(Check),
    () => ZoneQuestChecks.Run(Check),
    () => BehavioralCoverageChecks.Run(Check),
    () => NpcDialogueSocialChecks.Run(Check, Reject),
    () => QuestRuntimeRepairChecks.Run(Check),
    () => DataModelChecks.Run(Check, Reject),
    () => WorldPartitionChecks.Run(Check, Reject),
    () => EditorOperationChecks.Run(Check), () => SavingChecks.Run(Check), () => RegionChecks.Run(Check),
    () => VisualChecks.Run(Check, Reject),
    () => RigChecks.Run(Check, Reject),
    () => ContentAuthoringChecks.Run(Check),
    () => SelectionChecks.Run(Check),
    () => SceneStructureChecks.Run(Check, Reject),
    () => CompositeChecks.Run(Check),
    () => VariationChecks.Run(Check),
    () => ScaleChecks.Run(Check),
    () => TerrainChecks.Run(Check),
    () => CoverChecks.Run(Check),
    () => MountainBrushChecks.Run(Check),
    () => PassChecks.Run(Check), () => AirChecks.Run(Check), () => ClimbChecks.Run(Check),
    () => ReliefChecks.Run(Check),
    () => LedgeChecks.Run(Check),
    () => WeatherChecks.Run(Check),
    () => MatterChecks.Run(Check),
    () => MotionChecks.Run(Check),
    () => SmartBrushChecks.Run(Check),
    () => KeyMapChecks.Run(Check),
    () => LivingVillageChecks.Run(Check),
    () => FieldChecks.Run(Check),
    () => MarketChecks.Run(Check),
    () => HorseChecks.Run(Check),
    () => StoreChecks.Run(Check),
    () => LabourChecks.Run(Check),
    () => WaterChecks.Run(Check), () => SlamChecks.Run(Check), () => BonesChecks.Run(Check), () => PotionChecks.Run(Check), () => TalkChecks.Run(Check),
    () => QuickChecks.Run(Check), () => AudioChecks.Run(Check), () => SceneAudioChecks.Run(Check), () => BookAudioChecks.Run(Check),
    () => TheftChecks.Run(Check),
    () => TaleChecks.Run(Check),
    () => SouthernChecks.Run(Check, TheftChecks.World() with { Items = [], Assets = [], Placements = [], Habitats = [], Characters = [.. TheftChecks.World().Characters.Where(c => c.Role != "trader")] }),
    () => HouseChecks.Run(Check),
    Benchmark
];
for (var i = 0; i < suites.Length; i++) if (i % part[1] == part[0] - 1) suites[i]();
void Benchmark()
{
    var benchmark = GameBenchmark.Run(quick: true);
    Check(benchmark.Timings.Count > 0 && benchmark.Timings.All(t => t.P50Ms <= t.P95Ms && t.P95Ms <= t.P99Ms && t.P99Ms <= t.MaxMs) && benchmark.Sizes.All(s => s.Value > 0), "benchmark: every scene runs and reports ordered percentiles");
}
Console.WriteLine($"{checks} checks passed (including 116 TS spatial comparisons).");
