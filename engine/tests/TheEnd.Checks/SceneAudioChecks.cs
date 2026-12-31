using System.Text.Json;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

static class SceneAudioChecks
{
    public static void Run(Action<bool, string> check)
    {
        const string text = "Долгая фраза.";
        var catalog = new SceneAudio(JsonSerializer.Serialize(new { clips = new[] { new { sceneId = "story", lineIndex = 0, speakerCharacterId = "man", text, textSha256 = DialogueAudio.Hash(text), file = "lines/story.wav", seconds = 12 } } }));
        var scene = new SceneDefinition { Id = "story", Name = "Story", Lines = [new() { SpeakerCharacterId = "man", Text = text }] };
        var project = TheftChecks.World() with { Scenes = [scene] };
        var basis = new GameWorld(project, 1).State() with { Scene = new() { SceneId = scene.Id, Line = 1, Rest = 12 } };
        var playback = new SceneVoicePlayback(catalog);
        check(playback.Read(basis, project).Operation == SceneVoicePlayback.Action.Start && playback.Read(basis, project).Operation == SceneVoicePlayback.Action.None, "story audio: text appearance starts the matching voice once");
        check(playback.Read(basis with { Scene = basis.Scene! with { Paused = true } }, project).Operation == SceneVoicePlayback.Action.Pause
            && playback.Read(basis, project).Operation == SceneVoicePlayback.Action.Resume, "story audio: interruptions pause and resume the same sentence");
        check(playback.Read(basis with { Scene = null }, project).Operation == SceneVoicePlayback.Action.Stop && playback.Read(basis with { Scene = null }, project).Operation == SceneVoicePlayback.Action.None, "story audio: cancellation stops immediately and cannot replay a queued story");
        var edited = project with { Scenes = [scene with { Lines = [scene.Lines[0] with { Text = "Другой текст." }] }] };
        check(new SceneVoicePlayback(catalog).Read(basis, edited).Operation == SceneVoicePlayback.Action.None, "story audio: changed story text never plays obsolete words");
        check(catalog.MinimumSeconds(scene, 0) > 12 && catalog.MinimumSeconds(edited.Scenes[0], 0) == 0, "story audio: pacing includes the full matching recording and a small gap");
        var heroCharacter = basis.Actors[0].CharacterId;
        var heroScene = scene with { Lines = [scene.Lines[0] with { SpeakerCharacterId = heroCharacter }] };
        var heroCatalog = new SceneAudio(JsonSerializer.Serialize(new { clips = new[] { new { sceneId = scene.Id, lineIndex = 0, speakerCharacterId = heroCharacter, text, textSha256 = DialogueAudio.Hash(text), file = "lines/hero.wav", seconds = 12 } } }));
        check(new SceneVoicePlayback(heroCatalog).Read(basis, project with { Scenes = [heroScene] }).Operation == SceneVoicePlayback.Action.None, "story audio: the hero is silent in recorded scenes too");

        // Use the real recorded legend, including all 19 measured line durations.
        var recorded = SceneAudio.Default.Clips.Where(c => c.SceneId == "scene_marta_legend").OrderBy(c => c.LineIndex).ToArray();
        check(recorded.Length == 19, "story audio: all nineteen Marta lines are included in the runtime pack");
        if (recorded.Length != 19) return;
        var original = TheftChecks.World() with { Habitats = [], Quests = [], Dialogues = [] };
        var hero = new GameWorld(original, 1).State().Actors[0];
        var marta = original.Characters.First(c => c.Role == "neutral") with { Id = "q_marta", Name = "Марта", DialogueIds = ["audio_quiet"] };
        var firstPlace = original.Placements[0];
        var tale = new SceneDefinition { Id = recorded[0].SceneId, Name = "Легенда", Lines = [.. recorded.Select(c => new SceneLine { SpeakerCharacterId = c.Speaker, Text = c.Text, Pause = 0 })], EndEffects = [new() { Type = "set_flag", TargetId = "audio_story_done" }] };
        var quiet = new DialogueDefinition { Id = "audio_quiet", Name = "Тишина", NpcCharacterId = marta.Id, StartNodeId = "ask", Nodes = [new() { Id = "ask", Speaker = "npc", Text = "Рассказывать дальше?", Choices = [new() { Id = "quiet", Text = "Давай просто пойдём в тишине.", ActionType = "close", Effects = [new() { Type = "stop_scene", TargetId = tale.Id }, new() { Type = "set_flag", TargetId = "marta_silent" }] }] }] };
        var p = original with { Characters = [.. original.Characters, marta], Dialogues = [quiet], Scenes = [tale], Placements = [.. original.Placements, firstPlace with { Id = "audio_marta", Kind = "npc", X = hero.X + 1.5, Z = hero.Z, Overrides = new() { Links = new() { DefinitionId = marta.Id } } }] };
        GameWorld Begin()
        {
            var world = new GameWorld(p, 1); var state = world.State(); var actor = state.Actors.First(a => a.CharacterId == marta.Id);
            return GameWorld.Restore(p, state with { Scene = new() { SceneId = tale.Id, Line = 0, Rest = 0 }, Companion = new() { ActorId = actor.Id } }, world.Tick, 1);
        }
        var walking = Begin(); walking.Step(); var at = walking.State().Actors[0].X;
        walking.Input(new() { Type = "moveTo", X = at + 4, Z = hero.Z });
        for (var i = 0; i < (recorded[0].Seconds - .1) * 30; i++) walking.Step();
        check(walking.State().Scene?.Line == 1 && walking.State().Actors[0].X > at + 1, "story audio: walking continues while the whole first sentence finishes");
        var saved = walking.State();
        var loaded = GameWorld.Restore(p, saved with { Scene = saved.Scene! with { Rest = .01 } }, walking.Tick, 1); loaded.Step();
        check(loaded.State().Scene is { Line: 1 } resumed && resumed.Rest >= recorded[0].Seconds, "story audio: loading mid-sentence leaves enough time to replay it fully");
        var with = walking.State().Actors.First(a => a.CharacterId == marta.Id);
        check(walking.StartDialogue(with.Id, quiet.Id), "story audio: the player can interrupt Marta during the walk");
        walking.ChooseDialogue(quiet.Id, "quiet");
        for (var i = 0; i < 60; i++) walking.Step();
        check(walking.State().Scene is null && walking.State().Flags.Contains("marta_silent") && walking.State().Companion is not null, "story audio: asking for quiet cancels the story while Marta keeps following");
        var final = Begin(); var finalState = final.State();
        final = GameWorld.Restore(p, finalState with { Scene = new() { SceneId = tale.Id, Line = 19, Rest = .1 } }, final.Tick, 1);
        final.StartDialogue(final.State().Actors.First(a => a.CharacterId == marta.Id).Id, quiet.Id); final.Step();
        var remaining = final.State().Scene!.Rest;
        for (var i = 0; i < (recorded[^1].Seconds + 2) * 30; i++) final.Step();
        check(final.State().Scene is { Paused: true } held && Math.Abs(held.Rest - remaining) < .001 && !final.State().Flags.Contains("audio_story_done"), "story audio: opening a dialogue during the final phrase freezes its remaining time too");
        final.Input(new() { Type = "closeDialogue" });
        for (var i = 0; i < (recorded[^1].Seconds + 1) * 30; i++) final.Step();
        check(final.State().Scene is null && final.State().Flags.Contains("audio_story_done"), "story audio: the final phrase can finish after the interruption");
        var complete = Begin();
        for (var i = 0; i < 240 * 30 && !complete.State().Flags.Contains("audio_story_done"); i++) complete.Step();
        var spoken = complete.State().Log.Where(e => e.Kind == "say").Select(e => e.Text).ToArray();
        check(complete.State().Flags.Contains("audio_story_done") && complete.State().Scene is null && recorded.All(c => spoken.Count(t => t == c.Text) == 1), "story audio: the complete nineteen-line story reaches its end exactly once");
    }
}
