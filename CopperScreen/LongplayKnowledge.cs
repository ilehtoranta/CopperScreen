using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CopperScreen;

internal sealed record MechanicHypothesis(string Input, string Prediction, int Confirmed, int Failed,
    int Uncertain, double Confidence, string? SupportingObservation, string? ContraryObservation);

internal sealed record RecordedTest(string Prefix, LongplayTrialNote Note)
{
    internal static string Key(IEnumerable<GameLongplayStep> prefix) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(prefix)));

    internal static IEnumerable<RecordedTest> From(GameLongplayJournal journal) =>
        (journal.TrialMemory ?? []).Select(n => new RecordedTest(Key(journal.Steps.Take(n.Anchor)), n));

    internal static MechanicHypothesis[] Learn(IEnumerable<RecordedTest> tests)
    {
        static string Input(LongplayTrialNote n)
        {
            int target = TrialVariants.Target(n.Actions);
            var action = n.Actions[target < 0 ? n.Actions.Length - 1 : target];
            return action.Kind + "/" + action.Control;
        }
        // Also test a transferable prediction across different descriptions:
        // does a reported counter transition coincide with the intended effect?
        static IEnumerable<(string Prediction, LongplayTrialNote Note)> Predictions(RecordedTest test)
        {
            var n = test.Note;
            yield return (n.Expected, n);
            if (n.NoClickEffect) yield break;
            foreach (Match m in Regex.Matches(n.Evidence,
                @"\b([A-Za-z]{2,})(?: count| supply)? (?:drops|falls|rises|increases|decreases) from (\d{1,8})%? to (\d{1,8})%?",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                int change = int.Parse(m.Groups[3].Value) - int.Parse(m.Groups[2].Value);
                if (change == 0) continue;
                string direction = change < 0 ? "decreases" : "increases";
                yield return ($"When {m.Groups[1].Value} {direction}, the input achieves its intended visible effect.", n);
            }
        }
        // Keep concrete predictions distinct. A failed aim is evidence about
        // execution, not a refutation of what a successfully applied tool does.
        return tests.DistinctBy(t => (t.Prefix, JsonSerializer.Serialize(t.Note.Actions), t.Note.Expected))
            .SelectMany(Predictions)
            .GroupBy(t => (Input: Input(t.Note), Prediction: t.Prediction.Trim().ToLowerInvariant()))
            .Select(g =>
            {
                var observations = g.Select(t => t.Note).ToArray();
                var yes = observations.Where(n => n.Verdict == "confirmed").ToArray();
                var no = observations.Where(n => n.Verdict == "failed" && !n.NoClickEffect).ToArray();
                return new MechanicHypothesis(g.Key.Input, g.First().Prediction, yes.Length, no.Length,
                    observations.Length - yes.Length - no.Length, Math.Round((yes.Length + 1d) / (yes.Length + no.Length + 2), 3),
                    yes.LastOrDefault()?.Evidence, no.LastOrDefault()?.Evidence);
            }).ToArray();
    }

    // Extract only explicit numeric labels from checker observations. These
    // are reported readings, never used to certify a win or infer a reward.
    internal static IEnumerable<(string Label, string Value)> Readings(string evidence)
    {
        foreach (Match m in Regex.Matches(evidence,
            @"\b([A-Za-z]{2,})(?: count| supply)? (?:remains |is |reads |shows |drops |falls |rises |increases )(?:at |to |from \d+%? to )?(\d+%?)(?!\d)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            yield return (m.Groups[1].Value, m.Groups[2].Value);
    }
}

internal sealed record StrategyNode(int Source, int Anchor, string Prefix, int Forks, int Stalls, double Priority)
{
    internal static StrategyNode[] Rank(IReadOnlyList<GameLongplayJournal> journals, IReadOnlySet<string> visited)
    {
        var nodes = new Dictionary<string, (int Source, int Anchor, HashSet<string> Forks, int Stalls)>();
        for (int i = 0; i < journals.Count; i++)
        {
            var j = journals[i];
            if (j.Goal != journals[0].Goal || j.OriginPicture != journals[0].OriginPicture ||
                !Autonomous(j)) continue;
            var notes = j.TrialMemory ?? [];
            bool stalled = notes.Count(n => n.Anchor == j.Steps.Length) >= LongplayTrialNote.MaxAtAnchor;
            foreach (var n in notes.Where(n => n.Verdict == "confirmed" && n.Anchor < j.Steps.Length))
            {
                if (!n.Actions.SequenceEqual(j.Steps.Skip(n.Anchor).Take(n.Actions.Length).Select(s => s.Action))) continue;
                string prefix = RecordedTest.Key(j.Steps.Take(n.Anchor));
                if (visited.Contains(prefix)) continue;
                if (!nodes.TryGetValue(prefix, out var item)) item = (i, n.Anchor, new(), 0);
                item.Forks.Add(JsonSerializer.Serialize(n.Actions));
                if (stalled) item.Stalls++;
                nodes[prefix] = item;
            }
        }
        return nodes.Select(pair =>
        {
            var n = pair.Value;
            // Depth is a weak proxy for investment. Prefer unexplored forks
            // and reduce priority on repeated downstream failures.
            double score = Math.Log2(1 + n.Anchor) + 2d / n.Forks.Count - Math.Log2(1 + n.Stalls);
            return new StrategyNode(n.Source, n.Anchor, pair.Key, n.Forks.Count, n.Stalls, score);
        }).OrderByDescending(n => n.Priority).ThenBy(n => n.Source).ThenByDescending(n => n.Anchor).ToArray();
    }

    internal static bool Autonomous(GameLongplayJournal journal) =>
        journal.Requests > 0 && journal.Note == "" &&
        journal.Context is null or { Attempts: "", Verify: "", Views.Length: 0 };
}

internal sealed partial class CopperScreenGameLongplay
{
    internal MechanicHypothesis[] Lessons { get; set; } = [];
}
