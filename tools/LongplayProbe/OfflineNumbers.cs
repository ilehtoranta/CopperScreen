using CopperScreen;
using SkiaSharp;
using System.Text.Json;

internal static class OfflineNumbers
{
    internal static int Labels(string[] args)
    {
        if (args.Length < 3) throw new ArgumentException("--offline-labels <baseline.png> <picture.png> ...");
        static int[] Load(string path)
        {
            using var image = SKBitmap.Decode(path) ?? throw new InvalidDataException("Unreadable picture.");
            if (image.Width != CopperScreenGameLongplay.Width || image.Height != CopperScreenGameLongplay.Height)
                throw new InvalidDataException("Expected full longplay pictures.");
            return image.Pixels.Select(c => unchecked((int)(uint)c)).ToArray();
        }
        var baseline = Load(args[1]);
        foreach (var path in args.Skip(2))
            Console.WriteLine($"{Path.GetFileName(path)} {string.Join(" ",LongplayWords.Changed(Load(path),baseline,CopperScreenGameLongplay.Width,CopperScreenGameLongplay.Height))}");
        return 0;
    }

    internal static int Run(string[] args)
    {
        if (args.Length != 3) throw new ArgumentException("--offline-ocr <checkpoint> <new report file>");
        var journal = GameLongplayCheckpoint.Read(args[1]).Journal;
        string folder = Path.GetDirectoryName(Path.GetFullPath(args[1]))!;
        var frames = new[] { Path.Combine(folder,"start.png") }
            .Concat(Directory.EnumerateFiles(folder,"*-accepted.png").Order()).Where(File.Exists).ToArray();
        if (frames.Length == 0) throw new InvalidDataException("No recorded pictures in this checkpoint folder.");
        var tracker = new LongplayCounters();
        var observations = frames.Select(path =>
        {
            using var image = SKBitmap.Decode(path) ?? throw new InvalidDataException("Unreadable checkpoint picture.");
            var pixels = image.Pixels.Select(c => unchecked((int)(uint)c)).ToArray();
            var numbers = LongplayNumbers.Read(pixels,image.Width,image.Height);
            var readings = tracker.Update(numbers);
            Console.WriteLine(Path.GetFileName(path)+" "+string.Join(" ",readings.Where(r => r.Delta is not null and not 0)
                .Select(r => $"({r.Number.X},{r.Number.Y})={r.Number.Digits} [{r.Delta:+0;-0}]")));
            return new { Picture = Path.GetFileName(path), Numbers = numbers, Counters = readings };
        }).ToArray();
        using var output = new FileStream(args[2], FileMode.CreateNew);
        JsonSerializer.Serialize(output, new { journal.OriginPicture, observations });
        return 0;
    }
}
