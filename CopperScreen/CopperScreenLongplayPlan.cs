using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CopperScreen;

internal sealed record LongplayPlan(bool Current, int FirstLevel, int LastLevel, int? VideoFrom, int? GuideFrom)
{
    internal static LongplayPlan Default => new(false, 1, 3, 1, null);
    internal bool Valid => FirstLevel is >= 1 and <= 3 && LastLevel >= FirstLevel && LastLevel <= 3 &&
        (Current || FirstLevel == 1) && (VideoFrom != null || GuideFrom != null) &&
        (VideoFrom == null || VideoFrom >= FirstLevel && VideoFrom <= LastLevel) &&
        (GuideFrom == null || GuideFrom >= FirstLevel && GuideFrom <= LastLevel);

    internal string Describe() =>
        $"{(Current ? "Copy the currently running game without resetting it" : "Boot Lemmings in a separate read-only Amiga")}. " +
        $"Fun {FirstLevel}–{LastLevel}. " +
        (VideoFrom is int video ? $"Video from {(Current && video == FirstLevel ? "the copied frame" : $"Fun {video}")}. " : "") +
        (GuideFrom is int guide ? $"Written guide from {(Current && guide == FirstLevel ? "the copied frame" : $"Fun {guide}")}." : "");

    // Small local grammar: interpret the supported English/Finnish forms,
    // never send raw text or guess an unsupported game, difficulty or range.
    internal static bool TryParse(string? text, out LongplayPlan plan, out string error)
    {
        plan = Default;
        error = "Use an example below or state Lemmings, a Fun level/range, and video or guide.";
        if (string.IsNullOrWhiteSpace(text)) { error = ""; return true; }
        if (text.Length > 300) return false;
        string s = text.Trim().ToLowerInvariant();
        bool current = Regex.IsMatch(s, @"\b(continue|current game|from here|resume live|jatka|nykyisest[äa]|nykyinen|t[äa]st[äa])\b");
        bool fresh = Regex.IsMatch(s, @"\b(new|boot|reset|uusi|uuden|lataa|resetoi|alusta)\b");
        if (current && fresh) { error = "Choose either the current game or a fresh boot, not both."; return false; }
        if (Regex.IsMatch(s, @"\b(tricky|taxing|mayhem|oh no|cd32)\b")) { error = "Only the qualified Lemmings Fun levels 1–3 are supported."; return false; }
        if (!Regex.IsMatch(s, @"\blemmings\p{L}*\b") && !current) return false;
        const string videoWords = @"vide\p{L}*|movie|recording";
        const string guideWords = @"guide|walkthrough|instructions|ohje\p{L}*|peluuohje\p{L}*";
        string play = Regex.Replace(s, StartPattern(videoWords + "|" + guideWords), "");
        var range = Regex.Match(play, @"\b(\d+)\s*(?:-|–|—|\.\.|\bto\b)\s*(\d+)\b");
        var level = Regex.Match(play, @"\b(?:fun\s+(?:(?:level|kentt[äa])\s+)?|level\s+|kentt[äa]\s+)(\d+)\b");
        int first = 1, last = 3;
        if (range.Success)
        {
            if (!int.TryParse(range.Groups[1].Value, CultureInfo.InvariantCulture, out first) ||
                !int.TryParse(range.Groups[2].Value, CultureInfo.InvariantCulture, out last)) return false;
        }
        else if (level.Success)
        {
            if (!int.TryParse(level.Groups[1].Value, CultureInfo.InvariantCulture, out first)) return false;
            last = first;
        }
        else if (current)
        {
            error = "Specify the current Fun level (for example: Continue Lemmings Fun 2–3).";
            return false;
        }
        bool wantsVideo = Regex.IsMatch(s, $@"\b(?:{videoWords})\b");
        bool wantsGuide = Regex.IsMatch(s, $@"\b(?:{guideWords})\b");
        if (!wantsVideo && !wantsGuide) wantsVideo = true;
        if (!TryStart(s, videoWords, first, current, out int video) ||
            !TryStart(s, guideWords, first, current, out int guide))
        {
            error = "Choose a Fun level for each output start, or say 'from here' when copying the current game.";
            return false;
        }

        plan = new(current, first, last, wantsVideo ? video : null, wantsGuide ? guide : null);
        if (!plan.Valid)
        {
            error = !current && first != 1
                ? "A fresh boot starts at Fun 1. Set a later output start, for example: Lemmings Fun 1–3, video from Fun 2."
                : "Use Fun levels 1–3 and put each output start inside the playing range.";
            return false;
        }
        error = "";
        return true;
    }

    private static bool TryStart(string s, string output, int fallback, bool current, out int start)
    {
        start = fallback;
        var m = Regex.Match(s, StartPattern(output));
        if (m.Success) return int.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out start);
        var mentioned = Regex.Match(s, $@"\b(?:{output})\s+(?:(?:from|starting at|alkaen)\s+|(?:kent[äa]st[äa]|tasolta)\s+)([^,;.!?]+)");
        if (mentioned.Success)
            return current && Regex.IsMatch(mentioned.Groups[1].Value, @"^(?:here|now|the copied frame|t[äa]st[äa]|nyt)\b");
        return true;
    }

    private static string StartPattern(string output) =>
        $@"\b(?:{output})\s+(?:(?:from|starting at)\s+(?:(?:fun|level)\s+)?|(?:fun|kent[äa]st[äa]|tasolta)\s+)(\d+)\b";
}

internal sealed record LongplayGuideStep(int Level, int Field, string Kind, string Skill, int X, int Y, int Delay, int Fields)
{
    internal bool Valid => Level is >= 1 and <= 3 && Field is >= 0 and <= 100000 &&
        Kind != "restart" && CopperScreenLemmingsLongplay.Valid(new(Kind, Skill, X, Y, Delay, Fields));

    internal string Describe(int firstField) => Kind switch
    {
        "skill" => $"- Field {Field - firstField}: use **{Skill}** near ({X}, {Y}){BeforeClick()}, then allow {Fields} fields.",
        "click" => $"- Field {Field - firstField}: click ({X}, {Y}){BeforeClick()}, then wait {Fields} fields.",
        "finish" => $"- Field {Field - firstField}: end the round after enough rescues.",
        _ => $"- Field {Field - firstField}: let the game run for {Fields} fields."
    };

    private string BeforeClick() => Delay > 0 ? $" after waiting {Delay} fields at the target" : "";
}

internal sealed record LongplayOrigin(byte[] State, int X, int Y)
{
    internal const int MaxBytes = 24 * 1024 * 1024;
    internal string Digest { get; } = Convert.ToHexString(SHA256.HashData(State));
    internal static string PathFor(string checkpoint) => checkpoint + ".origin";
    internal bool Valid => State.Length is > 0 and <= MaxBytes && X is >= 0 and < 320 && Y is >= 0 and < 200;

    internal static LongplayOrigin Read(string checkpoint, string digest, int x, int y)
    {
        using var file = File.OpenRead(PathFor(checkpoint));
        if (file.Length is <= 0 or > MaxBytes) throw new InvalidDataException("Invalid local origin size.");
        var state = new byte[(int)file.Length];
        file.ReadExactly(state);
        var origin = new LongplayOrigin(state, x, y);
        if (!origin.Valid || origin.Digest != digest) throw new InvalidDataException("The saved local game origin no longer matches.");
        return origin;
    }

    internal void Write(string checkpoint) => CopperScreenAtomicFile.Write(PathFor(checkpoint), State, overwrite: false);
}
