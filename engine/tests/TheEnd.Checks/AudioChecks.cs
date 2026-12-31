using System.Text.Json;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

static class AudioChecks
{
    public static void Run(Action<bool, string> check)
    {
        var text = "Проверенная реплика.";
        string Manifest(string file) => JsonSerializer.Serialize(new { clips = new[] { new { file, textSha256 = DialogueAudio.Hash(text), bindings = new[] { new { kind = "dialogue_node", dialogueId = "quest", nodeId = "start" } } } } });
        var voice = new DialogueAudio(Manifest("lines/test.wav"));
        var talk = new ActiveDialogueState { DialogueId = "quest", NodeId = "start", NpcId = "npc", SpeakerName = "NPC", Text = text, Choices = [] };
        check(voice.Read(talk) == (true, "lines/test.wav") && voice.Read(talk) == (false, null), "audio: a recorded dialogue starts once, repeated frames never replay it");
        check(voice.Read(talk with { SpeakerId = GameWorld.PlayerId }) == (true, null), "audio: the hero's dialogue is silent even when a recording exists");
        check(voice.Read(talk with { SpeakerId = "npc" }) == (true, "lines/test.wav"), "audio: returning to the NPC still plays the matching line");
        check(voice.Read(talk with { NodeId = "unrecorded" }) == (true, null), "audio: an unrecorded next line stops the old voice");
        check(voice.Read(talk with { Text = "Изменённый текст." }) == (true, null), "audio: edited dialogue cannot play stale recorded words");
        check(voice.Read(null) == (true, null) && voice.Read(talk) == (true, "lines/test.wav"), "audio: closing stops speech and reopening can speak again");
        check(new DialogueAudio(Manifest("lines/../../outside.wav")).Read(talk) == (true, null), "audio: a voice pack cannot escape its folder");
        check(new DialogueAudio(Manifest("lines/test.wav")).Read(talk with { DialogueId = "ambient" }) == (true, null), "audio: matching text in NPC chatter is not voiced");
        check(WeatherAudio.Levels(0, Shelter.Open).Rain == 0 && WeatherAudio.Levels(1, Shelter.Open).Rain > WeatherAudio.Levels(.2, Shelter.Open).Rain, "audio: rain is silent in clear weather and follows its intensity");
        check(WeatherAudio.Levels(1, Shelter.Roof).Rain < WeatherAudio.Levels(1, Shelter.Open).Rain && WeatherAudio.Levels(1, Shelter.Inside, true) == (0, 0), "audio: shelter muffles rain, caves silence outdoor ambience");
        check(WeatherAudio.ForestLevel("forest_pine", 0, Shelter.Open) > 0 && WeatherAudio.ForestLevel(null, 0, Shelter.Open) == 0 && WeatherAudio.ForestLevel("forest_dunes", 0, Shelter.Open) == 0, "audio: forest birds belong to tree cover, not open ground or dunes");
        check(WeatherAudio.ForestLevel("forest_pine", 1, Shelter.Open) < WeatherAudio.ForestLevel("forest_pine", 0, Shelter.Open) && WeatherAudio.ForestLevel("forest_pine", 0, Shelter.Inside, true) == 0 && WeatherAudio.ForestLevel("forest_pine", 0, Shelter.Open, hour: 0) < WeatherAudio.ForestLevel("forest_pine", 0, Shelter.Open), "audio: birds quieten in rain and at night, and stay outside caves");
        var wood = TerrainMaterials.Stroke("audio_wood", "world-main", "forest_pine", 8, [new() { X = 50, Z = 50 }]);
        var woodland = new CoverField([wood], null, null, null, [], 100, 100);
        var clearing = new CoverField([wood, wood with { Id = "audio_clear", Material = "erase", Radius = 4 }], null, null, null, [], 100, 100);
        check(woodland.CoverAt(50, 50) == "forest_pine" && clearing.CoverAt(50, 50) is null && woodland.CoverAt(80, 80) is null, "audio: forest detection follows painted trees and erased clearings");
        var merchant = new DialogueAudio(JsonSerializer.Serialize(new { clips = new[] { new { file = "lines/shop.wav", textSha256 = DialogueAudio.Hash(text), bindings = new[] { new { kind = "merchant_event_text" } } } } }));
        var merchantEvent = new GameEvent { Tick = 1, Kind = "dialogue", Text = "Торговец: " + text };
        check(merchant.ReadEvent(merchantEvent, true) == "lines/shop.wav" && merchant.ReadEvent(merchantEvent with { Kind = "say" }, true) is null && merchant.ReadEvent(merchantEvent with { Kind = "error" }, false) is null, "audio: player-facing trader speech is voiced, NPC chatter and unrelated errors stay silent");
        check(merchant.Read(talk with { DialogueId = "stable" }) == (true, "lines/shop.wav"), "audio: the groom's recorded greeting plays in the stable dialogue");

        var project = TheftChecks.World();
        var basis = new GameWorld(project, 3).State() with { Log = [] };
        var hero = basis.Actors[0];
        var template = project.Characters.First(c => c.Id == hero.CharacterId);
        project = project with { Characters = [.. project.Characters, template with { Id = "audio_man", Role = "neutral" }, template with { Id = "audio_hare", Role = "neutral", MotionSet = "beast:hare_grey" }, template with { Id = "audio_wolf", Role = "neutral", MotionSet = "beast:wolf_grey" }] };
        var man = hero with { Id = "audio_npc", CharacterId = "audio_man", Look = "chibi-adult", X = hero.X + 1 };
        basis = basis with { Actors = [hero, man] };
        GameWorldState Hit(GameWorldState before, string target, int tick) => before with
        {
            Actors = [.. before.Actors.Select(a => a.Id == target ? a with { Hp = a.Hp - 1 } : a)],
            Log = [.. before.Log, new GameEvent { Tick = tick, Kind = "hit", Text = "hit", Amount = 1, SourceId = "source", TargetId = target }]
        };
        var cues = new SoundCues(); cues.Read(basis, project, 0);
        var hurt = Hit(basis, hero.Id, 1);
        check(cues.Read(hurt, project, 0).Any(c => c.Name == "pain_male"), "audio: the player's first hit is heard even after an empty initial log");
        hurt = Hit(hurt, hero.Id, 2);
        check(!cues.Read(hurt, project, 1).Any(c => c.Name.StartsWith("pain_")), "audio: repeated damage does not spam pain within four seconds");
        hurt = Hit(hurt, hero.Id, 3);
        check(cues.Read(hurt, project, 4.1).Any(c => c.Name == "pain_male"), "audio: the player's pain can sound again after the cooldown");
        hurt = Hit(hurt, man.Id, 4);
        check(!cues.Read(hurt, project, 4.2).Any(c => c.Name.StartsWith("pain_")), "audio: different people cannot overlap their pain voices");
        hurt = Hit(hurt, man.Id, 5);
        check(cues.Read(hurt, project, 5).Any(c => c.Name == "pain_male"), "audio: nearby NPCs also react to direct damage");
        var rabbit = man with { CharacterId = "audio_hare", Look = "hare_grey" };
        var animals = basis with { Actors = [hero, rabbit] };
        cues.Clear(); cues.Read(animals, project, 0);
        check(!cues.Read(Hit(animals, rabbit.Id, 1), project, 1).Any(c => c.Name.StartsWith("pain_")), "audio: animals never use human pain voices");
        cues.Clear(); cues.Read(animals, project, 0);
        var dead = animals with { Actors = [hero, rabbit with { Hp = 0, Action = "dead" }] };
        var death = cues.Read(dead, project, 1);
        check(death.Any(c => c.Name == "hare_death") && death.All(c => c.Name != "death"), "audio: a hare uses its own death sound, never the man's");
        var wolf = rabbit with { CharacterId = "audio_wolf" }; animals = basis with { Actors = [hero, wolf] };
        cues.Clear(); cues.Read(animals, project, 0);
        check(cues.Read(animals with { Actors = [hero, wolf with { Hp = 0, Action = "dead" }] }, project, 1).All(c => c.Name != "death"), "audio: animals without recordings have no human fallback");
        var armor = project.Items[0] with { Id = "audio_plate", Kind = "armor", Armor = 25, Composition = new() { Parts = [new() { Part = "нагрудник", MaterialId = "m_ingot_steel", Quantity = 1 }] } };
        var armored = project with { Items = [.. project.Items, armor], Characters = [.. project.Characters.Select(c => c.Id == "audio_man" ? c with { WornItemIds = [armor.Id] } : c)] };
        cues.Clear(); cues.Read(basis, armored, 0);
        check(cues.Read(Hit(basis, man.Id, 1), armored, 1).Any(c => c.Name == "clang"), "audio: a hit on metal armour selects a metallic impact");
        cues.Clear(); cues.Read(basis, project, 0);
        var bleed = Hit(basis, hero.Id, 1); bleed = bleed with { Log = [bleed.Log[^1] with { Bleeding = true }] };
        check(!cues.Read(bleed, project, 1).Any(c => c.Name.StartsWith("pain_")), "audio: damage over time does not repeatedly trigger pain barks");
    }
}
