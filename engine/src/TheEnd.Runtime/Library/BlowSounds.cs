namespace TheEnd.Runtime.Library;

/// <summary>The sounds of a fight, worked out as those of the doors are, until they have recordings: the air cut by a weapon, flesh, wood and iron.</summary>
public static class BlowSounds
{
    public static readonly IReadOnlyList<string> Names = ["raise", "swing", "swing_heavy", "hit", "hit_heavy", "punch", "clang", "parry", "guard_break", "bow", "arrow_hit",
        "forge_perfect", "forge_good", "forge_miss", "forge_cold", "forge_burst", "forge_fold", "forge_dip", "forge_bellows", "forge_grind"];
    public static byte[] Make(string name) => name switch
    {
        "raise" => DoorSounds.Swish(.09, .55, .35),
        "swing" => DoorSounds.Swish(.2, .5, .6),
        "swing_heavy" => DoorSounds.Swish(.36, .6, .28),
        "hit" => DoorSounds.Mix(.3, (0, 74, .06, 1, 1.6), (0, 128, .035, .8, 2.6), (.014, 190, .02, .5, 2.2)),
        "hit_heavy" => DoorSounds.Mix(.42, (0, 58, .085, 1, 1.8), (.01, 130, .04, .7, 2.4), (.05, 240, .02, .3, 2)),
        "punch" => DoorSounds.Mix(.18, (0, 135, .028, .9, 1.3)),
        "arrow_hit" => DoorSounds.Mix(.2, (0, 170, .025, .9, 2), (.008, 420, .012, .4, 1.4)),
        "bow" => DoorSounds.Mix(.26, (0, 205, .05, .7, .6), (.004, 410, .025, .35, .4)),
        "guard_break" => Ring(.5, .07, 1.6, 310, 742, 1130, 1711),
        "forge_perfect" => Ring(.9, .26, .7, 1320, 2650, 3990, 5290),
        "forge_good" => Ring(.45, .11, 1, 880, 1790, 2710, 3650),
        "forge_miss" => Ring(.22, .035, 1.6, 240, 530, 910),
        "forge_cold" => Ring(.3, .03, 2, 410, 1730, 3100),
        "forge_burst" => Ring(.7, .05, 2.6, 180, 790, 2350, 4210),
        "forge_fold" => Ring(.6, .09, 1.4, 390, 980, 1640, 2470),
        "forge_dip" => DoorSounds.Swish(1.3, .8, .9),
        "forge_bellows" => DoorSounds.Swish(.6, .4, .12),
        "forge_grind" => DoorSounds.Swish(.24, .3, .95),
        "parry" => Ring(.75, .2, .8, 1180, 2390, 3420, 5130, 6480),
        _ => Ring(.36, .075, 1.3, 540, 1290, 2210, 3380) // iron on a shield or a blade
    };
    /// <summary>Struck iron: tones that do not agree with each other, the higher the sooner gone, and a knock at the start.</summary>
    private static byte[] Ring(double seconds, double fall, double knock, params double[] tones)
    {
        var samples = new double[(int)(seconds * DoorSounds.Rate)]; uint noise = 362436069; var smooth = 0.0;
        for (var i = 0; i < samples.Length; i++)
        {
            var t = i / (double)DoorSounds.Rate; noise ^= noise << 13; noise ^= noise >> 17; noise ^= noise << 5; smooth += (noise / (double)uint.MaxValue * 2 - 1 - smooth) * .5;
            for (var n = 0; n < tones.Length; n++) samples[i] += Math.Sin(Math.Tau * tones[n] * t + n) * Math.Exp(-t / (fall / (1 + n * .45))) / (1.4 + n * .5);
            samples[i] += smooth * knock * Math.Exp(-t / .009);
        }
        return DoorSounds.Bytes(samples);
    }
}
