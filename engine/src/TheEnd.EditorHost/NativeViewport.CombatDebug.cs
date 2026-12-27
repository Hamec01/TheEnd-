using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>
/// Combat debug picture (F3): the body every blow must touch, the blade where it is and the ground it swept, the colour of the phase,
/// the reach, and where the last hits landed. It shows the game's own geometry: what is drawn here is what the game tests.
/// </summary>
public sealed partial class NativeViewport
{
    /// <summary>Whether the combat debug picture is on (F3 in play).</summary>
    public bool CombatDebug { get; private set; }
    public event Action? CombatDebugChanged;
    private void ToggleCombatDebug() { CombatDebug = !CombatDebug; renderDirty = true; CombatDebugChanged?.Invoke(); }

    private void DrawCombatDebug(GameWorldState world, ProjectDocument project, float px)
    {
        var line = Math.Max(px * 2, .02f);
        var hero = world.Actors[0];
        foreach (var actor in world.Actors)
        {
            if (actor.Action == "dead" || Math.Abs(actor.X - hero.X) > 40 || Math.Abs(actor.Z - hero.Z) > 30) continue;
            var at = new XPoint((float)actor.X, (float)actor.Z);
            DrawRing(at, (float)GameWorld.ActorRadius, line, new XColor(90, 220, 255, 200));
            if (actor.Id != hero.Id) DrawSenses(actor, line);
            if (MeleeView.Current(project, world, actor) is not { } attack) continue;
            var (fx, fz) = (actor.AttackFacingX ?? actor.FacingX, actor.AttackFacingZ ?? actor.FacingZ);
            var phase = actor.Action switch { "windup" => new XColor(255, 215, 60), "active" => new XColor(255, 60, 50), _ => new XColor(150, 150, 150) };
            DrawRing(at, (float)attack.Reach, line * .6f, phase * .35f);
            var progress = actor.Action switch { "windup" => 0, "active" => Math.Clamp(actor.ActionTime / (attack.ActiveMs / 1000), 0, 1), _ => 1 };
            // The ground the blade has swept so far in this blow, faint; then the blade a step ago and now.
            if (actor.Action != "windup")
                for (var i = 0; i <= 12; i++) DrawBlade(MeleeTrace.At(actor.X, actor.Z, fx, fz, attack, progress * i / 12), line * .7f, phase * .25f);
            if (actor.Action == "active")
            {
                var step = GameWorld.TickSeconds / (attack.ActiveMs / 1000);
                DrawBlade(MeleeTrace.At(actor.X, actor.Z, fx, fz, attack, Math.Max(0, progress - step)), line, phase * .55f);
            }
            DrawBlade(MeleeTrace.At(actor.X, actor.Z, fx, fz, attack, progress), line * 1.6f, phase);
        }
        // Where blows landed, for a second after they were seen.
        var now = DateTime.UtcNow;
        foreach (var hit in world.Log)
            if (hit.Kind == "hit" && hit.ContactX is { } cx && hit.ContactZ is { } cz && !hitsSeen.ContainsKey((hit.Tick, cx, cz))) hitsSeen[(hit.Tick, cx, cz)] = now;
        foreach (var (key, seen) in hitsSeen.ToList())
            if ((now - seen).TotalSeconds > 1) hitsSeen.Remove(key);
            else DrawRing(new((float)key.X, (float)key.Z), .12f, line * 1.5f, new XColor(255, 255, 255, 230));
    }
    /// <summary>For the author alone: what it sees ahead (blue), from where it hears a walk and one who sneaks (grey), smells (brown); under it how sure it is of the hero.</summary>
    private void DrawSenses(ActorState actor, float line)
    {
        if (actor.Team != "hostile" && actor.Growth is null && actor.Mood is null && (playCharacters.GetValueOrDefault(actor.CharacterId) is not { } peaceful || Beasts.BeastOf(peaceful.MotionSet) is null) || playCharacters.GetValueOrDefault(actor.CharacterId) is not { } character) return;
        var senses = Senses.Of(character); var at = new XPoint((float)actor.X, (float)actor.Z); var dull = actor.Mood == GameWorld.Sleeps ? (float)GameWorld.AsleepSight : 1; var half = (float)(senses.Arc * Math.PI / 360);
        if (dull == 1)
        {
            var middle = MathF.Atan2((float)actor.FacingZ, (float)actor.FacingX); var blue = new XColor(70, 130, 255, 170); XPoint? last = at;
            for (var i = 0; i <= 24; i++)
            {
                var angle = middle - half + 2 * half * i / 24; var next = at + new XPoint(MathF.Cos(angle), MathF.Sin(angle)) * (float)senses.Sight;
                if (last is { } before) DrawLine(before, next, line, blue); last = next;
            }
            DrawLine(last!.Value, at, line, blue);
        }
        DrawRing(at, (float)senses.Hearing * dull, line, new XColor(190, 195, 205, 130)); DrawRing(at, (float)(senses.Hearing * GameWorld.SneakNoise) * dull, line, new XColor(190, 195, 205, 130));
        if (senses.Smell > 0) DrawRing(at, (float)senses.Smell * dull, line, new XColor(190, 130, 60, 130));
        if (actor.Notice is { } sure) DrawLine(at + new XPoint(-.5f, .35f), at + new XPoint(-.5f + (float)sure, .35f), line * 3, actor.Aware == true ? new XColor(255, 60, 50) : new XColor(255, 215, 60));
    }
    private readonly Dictionary<(long Tick, double X, double Z), DateTime> hitsSeen = [];
    private void DrawBlade(MeleeTrace.Blade blade, float thickness, XColor color) =>
        DrawLine(new((float)blade.Ax, (float)blade.Az), new((float)blade.Bx, (float)blade.Bz), thickness, color);
}
