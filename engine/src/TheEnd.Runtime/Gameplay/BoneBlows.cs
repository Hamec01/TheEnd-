using System.Runtime.CompilerServices;
using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The blows of a skeleton that gathers itself again. Whole, it tears off an arm and clubs with it, strikes down with both hands, scratches quickly,
/// swings twice like a peasant and kicks. With one arm it strikes with that and kicks; without arms it only kicks. All are made from the one attack
/// the author has given the character: its damage and reach. Times agree with the painted movements (assets/lorik-skeleton-v1).
/// </summary>
public static class BoneBlows
{
    public const string OneArm = "bone_one_arm", Club = "bone_arm_club", Overhead = "bone_overhead", Scratch = "bone_scratch", Haymaker = "bone_haymaker", HaymakerOn = "bone_haymaker_2", Kick = "bone_kick", KickNoArms = "bone_kick_no_arms";
    private static readonly ConditionalWeakTable<AttackProfile, IReadOnlyList<AttackDefinition>> known = new();

    /// <summary>All of them; the first says how near it comes to strike.</summary>
    public static IReadOnlyList<AttackDefinition> Of(AttackProfile own) => known.GetValue(own, a =>
    [
        Blow(a, OneArm, "Удар рукой", 1, 0, 520, 150, 480, 45, -55),
        Blow(a, Club, "Удар оторванной рукой", 1.3, .7, 1000, 170, 420, 70, -60),
        Blow(a, Overhead, "Обеими руками сверху", 1.5, .1, 640, 160, 620, 25, -25),
        Blow(a, Scratch, "Царапает", .55, 0, 230, 130, 260, 40, -40),
        Blow(a, Haymaker, "Размашистый удар", .65, 0, 450, 150, 180, 75, -45),
        Blow(a, HaymakerOn, "Размашистый удар", .65, .1, 260, 150, 480, -75, 45),
        Blow(a, Kick, "Пинок", .7, 0, 480, 150, 440, 15, -15, 2),
        Blow(a, KickNoArms, "Пинок", .7, 0, 480, 150, 440, 15, -15, 2)
    ]);
    private static AttackDefinition Blow(AttackProfile a, string id, string name, double harm, double further, double windup, double active, double recovery, double from, double to, double push = 1) => new()
    {
        Id = id, Name = name, Type = "slash", Damage = a.Damage * harm, WindupMs = windup, ActiveMs = active, RecoveryMs = recovery, Reach = a.Range + further, ReachFrom = a.Range + further, TraceRadius = MeleeTrace.DefaultTraceRadius, ArcFrom = from, ArcTo = to,
        MaxTargets = 100, Push = (a.Push ?? TheEnd.Runtime.Library.MatterLaw.BlowOf(a.Damage)) * push
    };
    /// <summary>What it can do with the arms it has left, and how often: of a hundred.</summary>
    public static IReadOnlyList<(string Id, int Share)> With(int falls) => falls switch { 0 => [(Scratch, 28), (Haymaker, 24), (Overhead, 18), (Kick, 16), (Club, 14)], 1 => [(OneArm, 65), (Kick, 35)], _ => [(KickNoArms, 100)] };
    /// <summary>The painted movement of a blow, and which of its marked strikes it is.</summary>
    public static (string Strip, int Strike) StripOf(string? id) => id switch
    {
        Club => ("skeleton_attack_arm_club", 0), Overhead => ("skeleton_attack_overhead", 0), Scratch => ("skeleton_attack_scratch", 0), Haymaker => ("skeleton_attack_haymaker", 0), HaymakerOn => ("skeleton_attack_haymaker", 1),
        Kick => ("skeleton_attack_kick", 0), KickNoArms => ("skeleton_attack_kick_no_arms", 0), OneArm => ("skeleton_attack_one_arm", 0), _ => ("skeleton_attack", 0)
    };
}
