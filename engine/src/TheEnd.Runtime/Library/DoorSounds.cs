namespace TheEnd.Runtime.Library;

/// <summary>The sounds of a door, worked out instead of recorded: 16-bit mono samples. They give way to real ones when those come.</summary>
public static class DoorSounds
{
    public const int Rate = 22050;
    public static byte[] Make(string name) => name switch
    {
        "creak" => Creak(),
        "slam" => Mix(.45, (0, 70, .16, .95, .5)),
        "locked" => Mix(.42, (0, 210, .035, .5, .9), (.09, 190, .035, .45, .9), (.17, 220, .04, .5, .9)),
        "crack" => Mix(.3, (0, 240, .03, .8, 1.2), (.05, 420, .015, .4, 1)), // a blow on a barrel
        "hammer" => Mix(.22, (0, 330, .028, .9, .8), (.004, 1150, .012, .35, .3)), // the carpenter's, on a board
        "hoe" => Mix(.3, (0, 82, .05, .85, 1.1), (.05, 130, .03, .3, 1.3)), // into the earth
        "sow" => Swish(.28, .22, .9),
        "flail" => Mix(.34, (0, 118, .06, .9, 1.5), (.035, 190, .03, .35, 1.6)), // wood on straw
        "quern" => Swish(.6, .5, .12), // stone on stone
        "scythe" => Swish(.42, .45, .35),
        "smash" => Mix(.8, (0, 95, .09, 1, 1.4), (.03, 310, .03, .7, 1.6), (.09, 420, .025, .5, 1.5), (.16, 260, .03, .45, 1.2), (.27, 520, .02, .3, 1), (.38, 380, .02, .2, .8)), // and it goes to pieces
        _ => Mix(.95, (0, 150, .05, .8, .45), (.24, 146, .05, .85, .45), (.48, 152, .055, .9, .45)) // three knocks
    };
    /// <summary>Blows on wood: a low tone that falls quickly, and a rustle at its beginning.</summary>
    internal static byte[] Mix(double seconds, params (double At, double Tone, double Fall, double Loud, double Rough)[] blows)
    {
        var samples = new double[(int)(seconds * Rate)]; uint noise = 2463534242; var smooth = 0.0;
        foreach (var (at, tone, fall, loud, rough) in blows)
            for (var i = (int)(at * Rate); i < samples.Length; i++)
            {
                var t = i / (double)Rate - at; noise ^= noise << 13; noise ^= noise >> 17; noise ^= noise << 5; smooth += (noise / (double)uint.MaxValue * 2 - 1 - smooth) * .35;
                var body = Math.Sin(Math.Tau * tone * t * (1 - t * .5)) + .5 * Math.Sin(Math.Tau * tone * 2.3 * t) * Math.Exp(-t / (fall * .5));
                samples[i] += loud * (body * Math.Exp(-t / fall) * .6 + smooth * rough * Math.Exp(-t / .012));
            }
        return Bytes(samples);
    }
    /// <summary>A rustle that swells and falls: seed on the ground, a blade through straw. <paramref name="sharp"/> 0..1 lets more of the high through.</summary>
    internal static byte[] Swish(double seconds, double loud, double sharp)
    {
        var samples = new double[(int)(seconds * Rate)]; uint noise = 88172645; double low = 0, slow = 0;
        for (var i = 0; i < samples.Length; i++)
        {
            var t = i / (double)samples.Length; noise ^= noise << 13; noise ^= noise >> 17; noise ^= noise << 5; var white = noise / (double)uint.MaxValue * 2 - 1;
            low += (white - low) * (.2 + .6 * sharp); slow += (low - slow) * .08; samples[i] = (low - slow) * loud * Math.Pow(Math.Sin(Math.PI * Math.Pow(t, .7)), 2);
        }
        return Bytes(samples);
    }
    /// <summary>A dry hinge: short catches coming faster and slower, each ringing in the wood.</summary>
    private static byte[] Creak()
    {
        var samples = new double[(int)(.55 * Rate)]; double turn = 0, ringA = 0, ringB = 0, speedA = 0, speedB = 0;
        for (var i = 0; i < samples.Length; i++)
        {
            var t = i / (double)samples.Length; turn += (70 + 95 * Math.Sin(t * Math.PI) + 14 * Math.Sin(t * 41)) / Rate; var push = 0.0;
            if (turn >= 1) { turn -= 1; push = 1; }
            speedA += push - ringA * .055 - speedA * .035; ringA += speedA; speedB += push * .7 - ringB * .21 - speedB * .06; ringB += speedB;
            samples[i] = (ringA * .1 + ringB * .16) * Math.Sin(t * Math.PI);
        }
        return Bytes(samples);
    }
    internal static byte[] Bytes(double[] samples)
    {
        var bytes = new byte[samples.Length * 2]; var most = Math.Max(.01, samples.Max(Math.Abs));
        for (var i = 0; i < samples.Length; i++)
        {
            var tail = Math.Min(1, (samples.Length - i) / (Rate * .02)); var value = (short)(samples[i] / most * .85 * tail * short.MaxValue); bytes[i * 2] = (byte)value; bytes[i * 2 + 1] = (byte)(value >> 8);
        }
        return bytes;
    }
}
