using System.Security.Cryptography;
using System.Text.Json;

namespace CopperScreen;

internal sealed record GameLongplayJournal(string Goal, string Note, string VideoCue, string GuideCue,
    int? VideoStart, int? GuideStart, string OriginPicture, GameLongplayStep[] Steps, int MaxRequests, decimal BudgetUsd,
    int Requests, decimal EstimatedUsd, LongplayContext? Context = null, LongplayTrialNote[]? TrialMemory = null,
    LongplayMilestoneTrack? Milestones = null, ControlMemory[]? Controls = null, ReasoningState? Reasoning = null,
#if COPPERPLAY_SCOPED_MEMORY
    string? Learning = null, bool Practice = false, GameLongplayAction[]? Direct = null, DirectKnowledge? Knowledge = null, LongplayUsage? Usage=null, string? MemoryScope=null, string? ProcedureScope=null)
#else
    string? Learning = null, bool Practice = false, GameLongplayAction[]? Direct = null, DirectKnowledge? Knowledge = null, LongplayUsage? Usage=null)
#endif
{
    // Version 3 keeps the interactive setup moves followed by a compact
    // joystick tape. Older readers must not drop this suffix on save.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FeedbackRecording? Feedback { get; init; }

    public LongplayAttempts? VideoAttempts { get; init; }
}

internal sealed record GameLongplayCheckpoint(byte[] Origin, GameLongplayJournal Journal, Dictionary<string, byte[]> Swaps)
{
    internal const int MaxSwaps = 4;
    private const int Version = 2, FeedbackVersion = 3, MaxJournalBytes = 256 * 1024;

    // The shortest valid hold lasts one field. Allow a full serialized
    // action and picture digest per field, plus the original metadata budget.
    internal const int MaxDirectBytes=MaxJournalBytes+512*CopperScreenGameLongplay.MaxFields;
    private const int FeedbackBytes = 2 * FeedbackRecording.MaxFields;
    private static int ByteLimit(GameLongplayJournal journal) =>
        (journal.Direct == null ? MaxJournalBytes : MaxDirectBytes) + (journal.Feedback == null ? 0 : FeedbackBytes);

    internal static GameLongplayCheckpoint Read(string path)
    {
        CopperScreenAtomicFile.ValidateDestination(path);
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);
        int version = reader.ReadInt32();
        if (version is not (1 or Version or FeedbackVersion)) throw new InvalidDataException("This is not a supported longplay checkpoint.");
        int n = reader.ReadInt32(), length = reader.ReadInt32(), count = reader.ReadInt32();
        if (n is <= 0 or > CopperScreenGameLongplay.MaxOriginBytes || length <= 0 ||
            length > MaxDirectBytes + (version == FeedbackVersion ? FeedbackBytes : 0) ||
            count is < 0 or > MaxSwaps || stream.Length < 16L + n + length ||
            stream.Length > 16L + n + length + MaxSwaps * (4 + 2 * CopperScreenAdfImage.StandardAdfSize))
            throw new InvalidDataException("Invalid checkpoint size.");
        var state = reader.ReadBytes(n);
        var journal = JsonSerializer.Deserialize<GameLongplayJournal>(reader.ReadBytes(length))
            ?? throw new InvalidDataException("Invalid checkpoint journal.");
        if ((version == FeedbackVersion) != (journal.Feedback != null))
            throw new InvalidDataException("This Longplay version does not match the recording.");
        ValidateFeedback(journal, count);
        var swaps = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            int size = reader.ReadInt32();
            if (size is not (CopperScreenAdfImage.StandardAdfSize or CopperScreenAdfImage.StandardAdfSize * 2))
                throw new InvalidDataException("Invalid checkpoint disk size.");
            var disk = reader.ReadBytes(size);
            if (disk.Length != size || !swaps.TryAdd(Convert.ToHexString(SHA256.HashData(disk)), disk))
                throw new InvalidDataException("Invalid checkpoint disk data.");
        }
#if COPPERPLAY_SCOPED_MEMORY
        if (stream.Position != stream.Length || (journal.MemoryScope!=null && !CopperPlay.GameMemoryScope.Valid(journal.MemoryScope)) ||
            (journal.ProcedureScope!=null && (journal.MemoryScope==null || !CopperPlay.GameMemoryScope.Valid(journal.ProcedureScope))) ||
#else
        if (stream.Position != stream.Length ||
#endif
            journal.VideoAttempts is { Valid: false } ||
            journal.Goal is null || journal.Note is null || journal.VideoCue is null || journal.GuideCue is null || journal.Steps is null ||
            journal.Learning != null && !Digest(journal.Learning) ||
            journal.Reasoning is {PreviousUsd:<0} or {PreviousRequests:<0} ||
            !CopperScreenGameLongplay.ValidText(journal.Goal, 700, true) || !CopperScreenGameLongplay.ValidText(journal.Note, 300, true) ||
            !CopperScreenGameLongplay.ValidText(journal.VideoCue, 160, true) || !CopperScreenGameLongplay.ValidText(journal.GuideCue, 160, true) ||
            length>ByteLimit(journal) || journal.Direct==null && journal.Steps.Length>CopperScreenGameLongplay.MaxSteps ||
            journal.Context is { } context && !context.IsValid(journal.Steps.Length) ||
            !LongplayTrialNote.ValidAll(journal.TrialMemory, journal.Steps.Length) ||
            !ControlMemory.Valid(journal.Controls) ||
            journal.Milestones is { } milestones && !milestones.IsValid() ||
            !ValidMark(journal.VideoStart, journal.Steps.Length) || !ValidMark(journal.GuideStart, journal.Steps.Length) ||
            journal.Steps.Any(s => s?.Action == null || !(GameLongplayAction.Valid(s.Action) || journal.Direct!=null && s.Action.ValidHeld(true)) || !Digest(s.Picture) ||
                s.Swap != null && (!swaps.ContainsKey(s.Swap) || s.Action != new GameLongplayAction("wait", "", 25))) ||
            journal.Steps.Sum(s => s.Action.Duration) > CopperScreenGameLongplay.MaxFields ||
            journal.Knowledge is {} knowledge && (journal.Direct==null || !knowledge.Valid() ||
                knowledge.TrajectoryStart<0 || knowledge.TrajectoryStart>journal.Steps.Length || knowledge.Section?.Boundary>journal.Steps.Length || knowledge.Pending!=null && journal.Direct.Length!=0) ||
            journal.Direct is {} queue && (journal.Learning!=null || journal.Practice ||
                queue.Length>CopperPlay.InputMacro.MaxSegments || queue.Any(a=>a==null || !a.ValidHeld(true)) ||
                journal.Steps.Sum(s=>s.Action.Duration)+queue.Sum(a=>a.Duration)>CopperScreenGameLongplay.MaxFields ||
                journal.Steps.SkipWhile(s=>s.Action.Kind!="hold").Any(s=>s.Action.Kind!="hold")) ||
            !Digest(journal.OriginPicture) || new LongplayLimits(journal.MaxRequests, journal.BudgetUsd) !=
            LongplayLimits.Normalize(journal.MaxRequests, journal.BudgetUsd) ||
            journal.Requests < 0 || journal.Reasoning?.SpendingUsd==null && journal.Requests > journal.MaxRequests ||
            journal.Reasoning?.SpendingUsd is {} grant && (grant<(journal.Reasoning.PricingModel=="gpt-6-luna" ? .01m : LongplayLimits.RequestReserve) || journal.Learning==null && journal.Direct==null && journal.Feedback==null) ||
            journal.EstimatedUsd < 0 ||
            journal.EstimatedUsd > journal.Requests * 3m)
            throw new InvalidDataException("Invalid checkpoint data.");
        if(journal.Knowledge?.Recovery is {} recovery)
        {
#if COPPERPLAY_ADAPTIVE
            recovery.Validate(journal);
#else
            throw new InvalidDataException("This checkpoint requires an adaptive recovery build.");
#endif
        }
        return new(state, journal, swaps);

        static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
        static bool ValidMark(int? mark, int steps) => mark is null || mark.Value >= 0 && mark.Value <= steps;
    }

    private static void ValidateFeedback(GameLongplayJournal journal, int swaps)
    {
        if (journal.Feedback is not { } recording) return;
        recording.Validate(allowOpening: true);
        if (recording.Edition is not (FeedbackDriver.Forest or FeedbackDriver.Islands) ||
            swaps != 0 || journal.Learning != null || journal.Practice || journal.Knowledge != null ||
            journal.Direct is { Length: > 0 } ||
            journal.Reasoning is not { PricingModel: FeedbackDriver.Model, SpendingUsd: >= .01m and <= LongplayLimits.MaximumUsd,
                Revision: > 0 } state || state.Experiment == Guid.Empty || state.SpendingUsd > journal.BudgetUsd)
            throw new InvalidDataException("Invalid autonomous Longplay checkpoint.");
    }

    internal static void Write(string path, byte[] origin, GameLongplayJournal journal,
        IReadOnlyDictionary<string, byte[]> swaps, bool replace)
    {
        ValidateFeedback(journal, swaps.Count);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(journal);
        if (bytes.Length > ByteLimit(journal)) throw new InvalidDataException("The private journal exceeds the checkpoint size limit.");
        CopperScreenAtomicFile.WriteSnapshot(path, stream =>
        {
            using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            writer.Write(journal.Feedback == null ? Version : FeedbackVersion);
            writer.Write(origin.Length);
            writer.Write(bytes.Length);
            writer.Write(swaps.Count);
            writer.Write(origin);
            writer.Write(bytes);
            foreach (var disk in swaps.Values)
            {
                writer.Write(disk.Length);
                writer.Write(disk);
            }
        }, beforePublish: null, replace: replace);
    }
}
