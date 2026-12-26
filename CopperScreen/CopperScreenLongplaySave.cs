using System.Text.Json;

namespace CopperScreen;

internal sealed record LongplayMark(int Field, string Digest);

internal sealed record LongplaySave(
    int Version, int Level, int Field, string Digest, LongplayInput[] Inputs, LongplayMark[] Marks,
    int Attempts, int StartX, int StartY, string? StartSkill,
    int X, int Y, string? SelectedSkill, int[] Used, string Prior,
    LongplayLimits Limits, int Requests, decimal EstimatedUsd, LongplayGuidance? Guidance = null,
    LongplayPlan? Plan = null, string? OriginDigest = null, int OriginX = 0, int OriginY = 0,
    LongplayGuideStep[]? GuideSteps = null, LongplayUsage? Usage=null, string? RomDigest = null)
{
    public LongplayAttempts? VideoAttempts { get; init; }

    internal const int CurrentVersion = 1;
    private const int MaxBytes = 2 * 1024 * 1024;

    internal static LongplaySave Read(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length is <= 0 or > MaxBytes)
            throw Invalid();
        try { return (JsonSerializer.Deserialize<LongplaySave>(file) ?? throw Invalid()).Validate(); }
        catch (JsonException) { throw Invalid(); }
    }

    internal void CheckFirmware(string digest)
    {
        if (digest != (RomDigest ?? LongplayMedia.LegacyRomDigest))
            throw new InvalidDataException("This checkpoint uses different firmware. Select the original CopperStart Full ROM used to record it.");
    }

    internal LongplaySave Validate()
    {
        var plan = Plan ?? LongplayPlan.Default;
        int span = Level - plan.FirstLevel + 1;
        if (VideoAttempts is { Valid: false } || Version != CurrentVersion || (RomDigest != null && !LongplayMedia.SupportsFirmware(RomDigest)) ||
            !plan.Valid || Level < plan.FirstLevel || Level > plan.LastLevel ||
            Field < (plan.Current ? 0 : 13850) || Field > 100000 ||
            (plan.Current ? !IsDigest(OriginDigest) || !Point(OriginX, OriginY) : OriginDigest != null) ||
            !IsDigest(Digest) || Inputs is null || Inputs.Length > 12000 || (!plan.Current && Inputs.Length == 0) ||
            Marks is null || (Marks.Length != span * 2 - 1 && Marks.Length != span * 2) ||
            (GuideSteps != null && (GuideSteps.Length > 2500 || GuideSteps.Any(step =>
                step is null || !step.Valid || step.Level < plan.GuideFrom || plan.GuideFrom == null ||
                step.Level > Level || step.Field > Field))) ||
            Attempts is < 0 or > 2 || !Point(StartX, StartY) || !Point(X, Y) ||
            !KnownSkill(StartSkill) || !KnownSkill(SelectedSkill) ||
            Used is null || Used.Length != 8 || Used.Any(n => n is < 0 or > 300) ||
            Prior is null || Prior.Length > 240 || (Guidance != null && !Guidance.Valid) ||
            Limits != LongplayLimits.Normalize(Limits.MaxRequests, Limits.BudgetUsd) ||
            Requests < 0 || Requests > Limits.MaxRequests || EstimatedUsd < 0 ||
            EstimatedUsd > Math.Max(Limits.BudgetUsd, Requests * 2.248m) ||
            (Requests == 0 && EstimatedUsd != 0))
            throw Invalid();

        int field = -1;
        foreach (var e in Inputs)
        {
            if (e is null || e.Frame < 0 || e.Frame < field || e.Frame >= Field ||
                e.MouseDeltaX is < -100 or > 100 || e.MouseDeltaY is < -100 or > 100 ||
                e.MouseButtons is < 0 or > 1 || (e.AdfPath is not null && e.AdfPath != "lemmings2.adf"))
                throw Invalid();
            field = e.Frame;
        }
        field = plan.Current ? -1 : 13849;
        foreach (var mark in Marks)
        {
            if (mark is null || mark.Field <= field || mark.Field > Field || !IsDigest(mark.Digest))
                throw Invalid();
            field = mark.Field;
        }
        if (Marks.Length == span * 2 && Marks[^1] != new LongplayMark(Field, Digest))
            throw Invalid();
        return this;
    }

    private static bool IsDigest(string? text) => text is { Length: 64 } && text.All(Uri.IsHexDigit);
    private static bool Point(int x, int y) => x is >= 0 and < 320 && y is >= 0 and < 200;
    private static bool KnownSkill(string? s) => s == null ||
        CopperScreenLemmingsLongplay.Valid(new("skill", s, 0, 0, 0, 0));
    private static InvalidDataException Invalid() =>
        new("This longplay checkpoint is damaged or was made with an unsupported version.");

    internal void Write(string path)
    {
        Validate();
        string staged = path + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            using (var stream = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, this);
                stream.Flush(flushToDisk: true);
            }
            File.Move(staged, path, overwrite: true);
        }
        finally { File.Delete(staged); }
    }

    // The sidecar stays in place. Unlinking it could let two processes lock different inodes.
    internal static FileStream Lock(string path) =>
        new(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
}

internal sealed record LongplayIntervention(LongplayObservation Observation, string Reason,
    bool CanUseAi, bool NeedsRestart = false, bool RestartFromCopy = false);

internal sealed record LongplayChoice(LongplayAction? Action = null, bool UseAi = false, string? LevelNote = null);

internal sealed record LongplayGuidance(string Fun1 = "", string Fun2 = "", string Fun3 = "")
{
    internal const int MaxLength = 240;
    internal bool Valid => ValidNote(Fun1) && ValidNote(Fun2) && ValidNote(Fun3);

    internal static bool ValidNote(string? text) => text is { Length: <= MaxLength } &&
        !text.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t'));

    internal string ForLevel(int level) => level switch
    {
        1 => Fun1, 2 => Fun2, 3 => Fun3, _ => throw new ArgumentOutOfRangeException(nameof(level))
    };

    internal LongplayGuidance WithLevel(int level, string note) => level switch
    {
        1 => this with { Fun1 = note }, 2 => this with { Fun2 = note }, 3 => this with { Fun3 = note },
        _ => throw new ArgumentOutOfRangeException(nameof(level))
    };
}
