using CopperScreen;
using System.Text.Json;

internal sealed class StrategyArchive
{
    readonly List<string> paths = [];
    readonly List<GameLongplayJournal> journals = [];
    readonly Dictionary<string, RecordedTest> tests = [];
    readonly HashSet<string> visited = [];
    readonly GameLongplayJournal origin;
    readonly byte[] machine;
    internal StrategyArchive(GameLongplayCheckpoint saved, IEnumerable<string> sources)
    {
        origin = saved.Journal;
        machine = saved.Origin;
        foreach (var path in sources.OrderBy(File.GetLastWriteTimeUtc))
            Include(path, GameLongplayCheckpoint.Read(path));
    }

    internal void Include(string path, GameLongplayCheckpoint checkpoint)
    {
        var j = checkpoint.Journal;
        if (j.Goal != origin.Goal || !StrategyNode.Autonomous(j) ||
            j.OriginPicture != origin.OriginPicture || !machine.AsSpan().SequenceEqual(checkpoint.Origin)) return;
        paths.Add(path);
        journals.Add(j);
        string folder = Path.GetDirectoryName(path)!;
        string visit = Path.Combine(folder, "fork.txt");
        if (File.Exists(visit)) visited.Add(File.ReadAllText(visit));
        foreach (var test in RecordedTest.From(j)) Remember(test);
        foreach (var file in Directory.EnumerateFiles(folder, "*.observation.json").Order())
        {
            if (new FileInfo(file).Length > 16384) continue;
            try
            {
                if (JsonSerializer.Deserialize<RecordedTest>(File.ReadAllBytes(file)) is { Note: { } note } test &&
                    LongplayTrialNote.ValidAll([note], j.Steps.Length) &&
                    test.Prefix == RecordedTest.Key(j.Steps.Take(note.Anchor))) Remember(test);
            }
            catch (JsonException) { } // An interrupted optional observation cannot invalidate a checkpoint.
        }
    }

    void Remember(RecordedTest test) => tests.TryAdd(JsonSerializer.Serialize(test), test);

    internal void Capture(string folder, int index, CopperScreenGameLongplay game)
    {
        if (game.TrialMemory.LastOrDefault() is { } note)
        {
            var test = new RecordedTest(RecordedTest.Key(game.Steps.Take(note.Anchor)), note);
            Remember(test);
            File.WriteAllBytes(Path.Combine(folder, $"{index:D3}.observation.json"), JsonSerializer.SerializeToUtf8Bytes(test));
        }
        if (game.TakeSearch() is { } report)
        {
            File.WriteAllBytes(Path.Combine(folder, $"{index:D3}.search.json"), JsonSerializer.SerializeToUtf8Bytes(report));
            if (report.Sheet != null) File.WriteAllBytes(Path.Combine(folder, $"{index:D3}.search.png"), report.Sheet);
        }
    }

    internal MechanicHypothesis[] Lessons => RecordedTest.Learn(tests.Values);
    internal StrategyNode[] Frontier => StrategyNode.Rank(journals, visited);
    internal string Source(StrategyNode node) => paths[node.Source];
    internal void Visit(string folder, string prefix)
    {
        visited.Add(prefix);
        File.WriteAllText(Path.Combine(folder, "fork.txt"), prefix);
    }

    internal void Report(string folder)
    {
        var readings = tests.Values.SelectMany(t => RecordedTest.Readings(t.Note.Evidence)
            .Select(r => new { t.Prefix, t.Note.Verdict, r.Label, r.Value })).ToArray();
        var branches = Frontier.Select(n => new { Node = n, Checkpoint = Path.GetFileName(Path.GetDirectoryName(Source(n))) });
        File.WriteAllBytes(Path.Combine(folder, "strategy.json"), JsonSerializer.SerializeToUtf8Bytes(new
        {
            Sources = paths.Count, Tests = tests.Count, Lessons, Readings = readings, Branches = branches
        }, new JsonSerializerOptions { WriteIndented = true }));
    }
}
