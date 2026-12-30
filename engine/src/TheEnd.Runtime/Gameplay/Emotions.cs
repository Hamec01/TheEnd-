namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// What a face shows while its owner speaks. The author may name it; where they did not, it is read from the words themselves, so an old quest has living faces too.
/// </summary>
public static class Emotions
{
    public const string Neutral = "neutral", Happy = "happy", Angry = "angry", Sad = "sad", Surprised = "surprised", Pain = "pain", Disgust = "disgust";
    private static readonly string[] Sorrow = ["умер", "мертв", "мёртв", "погиб", "похорон", "прости", "жаль", " плач", "слёз", "никого нет", "нет больше", "одна осталась", "один остался", "не вернул", " беда", " горе ", " увы ", " эх "];
    private static readonly string[] Wrath = ["убью", "сволоч", "скотина", "мерзав", "подлец", "вон отсюда", "проваливай", "заткн", "псы", "дурак", "нахрен", "к чёрту", "к черту", "нечисть", "предател", " вор ", " стража ", "как ты смеешь", "что ты наделал"];
    private static readonly string[] Joy = ["ха-ха", "хах", "хе-хе", "спасибо", "благодар", " рад ", " рада ", "отлично", "славно", "здорово", "люблю", "любим", " ура ", "повезло", "счасть", "красав", "добро пожаловать"];
    private static readonly string[] Scorn = [" фу ", "тьфу", "вонь", "воня", "мерзост", "гадость", "позор", "нищ"];

    public static string Of(string text, string? told = null, bool loud = false)
    {
        if (told is not null) return told;
        var words = " " + string.Concat(text.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : ' ')) + " "; bool Has(string[] any) => any.Any(w => words.Contains(w, StringComparison.Ordinal));
        if (Has(Wrath)) return Angry; if (text.Contains("?!") || text.Contains("!?")) return Surprised;
        if (Has(Joy)) return Happy; if (Has(Sorrow)) return Sad; if (Has(Scorn)) return Disgust;
        return loud && text.Contains('!') ? Angry : Neutral;
    }
    /// <summary>The face of one who listens to it.</summary>
    public static string Listening(string spoken) => spoken switch { Happy => Happy, Sad or Pain => Sad, Angry or Surprised => Surprised, _ => Neutral };

    private static readonly string[] Plain = ["a", "m", "e", "o", "rest", "f", "e", "a", "m", "o"];
    /// <summary>The face with the mouth of this moment: lips move while the words are being said, and close after them.</summary>
    public static string Speaking(string emotion, double seconds, int letters)
    {
        if (seconds > SaysFor(letters)) return emotion; var at = (int)(seconds * 8.5);
        var pause = (at * 7 + at / 5) % 11 == 0; // a breath between words
        return emotion switch
        {
            Angry => pause ? Angry + ":clench" : at % 3 == 0 ? Angry + ":clench" : Angry + ":shout",
            Surprised => at % 4 == 0 ? Surprised + ":surprise" : at % 2 == 0 ? Surprised + ":gasp" : Surprised + ":" + Plain[at % Plain.Length],
            Pain => at % 2 == 0 ? Pain + ":pain" : Pain + ":clench",
            _ => emotion + ":" + (pause ? "rest" : Plain[at % Plain.Length])
        };
    }
    /// <summary>How long it takes to say so many letters, seconds.</summary>
    public static double SaysFor(int letters) => Math.Clamp(letters / 15.0, .6, 9);
    /// <summary>How the whole figure goes with the feeling: aside and up from its place, metres, and a lean. Small, but seen from afar.</summary>
    public static (double X, double Up, double Lean) Sway(string emotion, double seconds) => emotion switch
    {
        Angry => (Math.Sin(seconds * 34) * .022 * Math.Exp(-(seconds % 1.6) * 2.4), 0, .05 + .03 * Math.Sin(seconds * 5)),
        Happy => (0, Math.Abs(Math.Sin(seconds * 5.2)) * .055, .035 * Math.Sin(seconds * 5.2)),
        Sad => (0, -.015, .055 + .012 * Math.Sin(seconds * 1.3)),
        Surprised => (0, seconds < .32 ? Math.Sin(seconds / .32 * Math.PI) * .2 : 0, -.05),
        Pain => (Math.Sin(seconds * 40) * .014, 0, .08), Disgust => (0, 0, -.07),
        _ => (0, Math.Abs(Math.Sin(seconds * 3.4)) * .016, 0)
    };
}
