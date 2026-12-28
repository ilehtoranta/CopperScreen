using System.Buffers.Binary;
using Avalonia.Controls;
using CopperMod.Amiga.Lightweight;
using CopperScreen;
using SkiaSharp;

namespace CopperScreen.Tests;

public sealed class LongplayVideoTests
{
    private static readonly LongplayVideoInfo Assisted = new("Synthetic run", "Amiga 500", 9, "GPT-6 Luna", new());
    private static readonly byte[] Audio = Enumerable.Repeat((byte)0x53, 960 * 4).ToArray();

    [Theory]
    [InlineData(400, 50.08)]
    [InlineData(200, 50.08)]
    [InlineData(400, 59.94)]
    public void CardsKeepWholeSecondSilenceAndOriginalGameplay(int height, double hz)
    {
        var settings = new LongplayVideoOptions();
        var info = Assisted with { Attempts = new(Restarts: 2, Rejected: 4, DiscardedFields: 8534) };
        byte[] file = Encode(settings, info, height, hz);
        var packets = Packets(file);
        int start = (int)Math.Round(3 * hz);
        Assert.Equal(start + 1 + (int)Math.Round(5 * hz), packets.Count);
        Assert.Equal(30_000, packets[start].Time);
        Assert.Equal(30_200, packets[start + 1].Time);
        Assert.Equal(Audio, packets[start].Pcm);
        Assert.Equal(3 * 48000 * 4, packets.Take(start).Sum(p => p.Pcm.Length));
        Assert.Equal(5 * 48000 * 4, packets.Skip(start + 1).Sum(p => p.Pcm.Length));
        Assert.All(packets.Where((_, i) => i != start), p => Assert.True(p.Pcm.AsSpan().IndexOfAnyExcept((byte)0) < 0));
        Assert.False(packets[0].Png.SequenceEqual(packets[^1].Png));
        using var game = SKBitmap.Decode(packets[start].Png);
        Assert.Equal(640, game.Width);
        Assert.Equal(height + height * 26 / 400, game.Height);
        var pixels = game.Pixels;
        Assert.All(pixels.Take(640 * height).Distinct(), pixel => Assert.Equal(new SKColor(0x12, 0x34, 0x56), pixel));
        Assert.Contains(pixels.Skip(640 * height), pixel => pixel != SKColors.Black);
        if (Environment.GetEnvironmentVariable("COPPERSCREEN_CAPTURE_PROOF") is { Length: > 0 } dir)
        {
            string tag = $"longplay-{height}-{(int)hz}";
            File.WriteAllBytes(Path.Combine(dir, tag + ".mkv"), file);
            File.WriteAllBytes(Path.Combine(dir, tag + "-open.png"), packets[0].Png);
            File.WriteAllBytes(Path.Combine(dir, tag + "-play.png"), packets[start].Png);
            File.WriteAllBytes(Path.Combine(dir, tag + "-end.png"), packets[^1].Png);
        }
    }

    [Fact]
    public void ManualDefaultAndCleanOrDisabledExportsMatchRawMatroskaByteForByte()
    {
        using var raw = new MemoryStream();
        using (var movie = new CopperScreenMatroska(raw, 640, 400, 48000, 50))
            movie.Write(Enumerable.Repeat(0x123456, 640 * 400).ToArray(), 640, 400, Audio);
        var expected = raw.ToArray();
        Assert.Equal(expected, Encode(new(), Assisted with { Requests = 0 }));
        Assert.Equal(expected, Encode(new(Mode: LongplayVideoMode.Clean), Assisted));
        Assert.Equal(expected, Encode(new(Watermark: false, TitleCard: false, Statistics: false), Assisted));
    }

    [Theory]
    [InlineData(true, false, 51)]
    [InlineData(false, true, 101)]
    [InlineData(false, false, 1)]
    public void EachCardCanBeEnabledAlone(bool title, bool stats, int expected)
    {
        var options = new LongplayVideoOptions(LongplayVideoMode.All, Watermark: false, TitleCard: title,
            Statistics: stats, TitleSeconds: 1, StatisticsSeconds: 2);
        var packets = Packets(Encode(options, Assisted with { Requests = 0 }));
        Assert.Equal(expected, packets.Count);
        Assert.Equal(Audio, packets[title ? 50 : 0].Pcm);
        using var picture = SKBitmap.Decode(packets[0].Png);
        Assert.Equal(400, picture.Height);
    }

    [Fact]
    public void TurningOffCreditHidesModelAndCountEvenOnTheCards()
    {
        var options = new LongplayVideoOptions(LongplayVideoMode.All, AiCredit: false, TitleSeconds: 1, StatisticsSeconds: 1);
        Assert.Equal(Encode(options, Assisted with { Requests = 0, Model = null }), Encode(options, Assisted));
        Assert.False(Encode(options with { AiCredit = true }, Assisted).SequenceEqual(Encode(options, Assisted)));
    }

    [Fact]
    public void WatermarkFollowsPositionAndOpacity()
    {
        foreach (var position in Enum.GetValues<WatermarkPosition>().Where(p => p != WatermarkPosition.BelowPicture))
        {
            var options = new LongplayVideoOptions(Position: position, Opacity: 40);
            var mark = LongplayVideoArt.Watermark(640, 400, 400, options, true);
            Assert.NotEmpty(mark);
            Assert.All(mark, pixel =>
            {
                Assert.Equal(position is WatermarkPosition.TopLeft or WatermarkPosition.BottomLeft, pixel.Index % 640 < 320);
                Assert.Equal(position is WatermarkPosition.TopLeft or WatermarkPosition.TopRight, pixel.Index / 640 < 200);
            });
            Assert.InRange(mark.Max(m => m.Blend(0) & 255), 95, 102);
            var faint = LongplayVideoArt.Watermark(640, 400, 400, options with { Opacity = 20 }, true);
            Assert.InRange(faint.Max(m => m.Blend(0) & 255), 47, 51);
        }
    }

    [Fact]
    public void CreditUsesWholeBudgetAndOnlyKnownModels()
    {
        var budget = new LongplayBudget();
        budget.Begin(null, model: "gpt-6-luna");
        LongplayVideoInfo Info() => LongplayVideoInfo.Create("Title", "Amiga", budget, new());
        Assert.Equal("GPT-6 Luna", Info().Model);
        budget.State = new(PreviousRequests: 40);
        Assert.Equal(41, Info().Requests);
        Assert.Null(Info().Model);
        budget.State = null;
        budget.Usage = new(Recent: [new("private model string", .01m)]);
        Assert.Null(Info().Model);
    }

    [Fact]
    public void CheckedExportPreservesCheckpointAndInputAndCleansUpOnCancellation()
    {
        var temp = Directory.CreateTempSubdirectory("video-export-");
        try
        {
            using var seed = new LightweightA500Machine(new());
            seed.ExecuteFrame();
            using var origin = new MemoryStream();
            seed.SaveState(origin);
            origin.Position = 0;
            using var game = new CopperScreenGameLongplay(seed.CreateStateCandidate(origin), "private goal", LongplayLimits.Default);
            game.Apply(new("wait", "", 2));
            game.VideoStart = 1;
            game.GuideStart = 0;
            game.Apply(new("wait", "", 3));
            string checkpoint = Path.Combine(temp.FullName, "before.game-longplay");
            game.Save(checkpoint, false);
            var before = File.ReadAllBytes(checkpoint);
            var clean = game.Export(temp.FullName, default);
            var options = new LongplayVideoExport(new(LongplayVideoMode.All, Watermark: false, TitleSeconds: 1,
                Framing: PictureFraming.Original), "Public title");
            var styled = game.Export(temp.FullName, default, options);
            var raw = Packets(File.ReadAllBytes(clean.Video!));
            var frames = Packets(File.ReadAllBytes(styled.Video!)).Where(p => p.Time >= 10_000).Take(raw.Count).ToList();
            Assert.Equal(4, raw.Count);
            Assert.Equal(raw.Count, frames.Count);
            for (int i = 0; i < raw.Count; i++)
            {
                Assert.Equal(raw[i].Png, frames[i].Png);
                Assert.Equal(raw[i].Pcm, frames[i].Pcm);
                Assert.Equal(raw[i].Time + 10_000, frames[i].Time);
            }
            Assert.Equal(File.ReadAllText(clean.Guide!), File.ReadAllText(styled.Guide!));
            Assert.DoesNotContain("Public title", File.ReadAllText(styled.Replay));
            game.Save(checkpoint, true);
            Assert.Equal(before, File.ReadAllBytes(checkpoint));
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            Assert.Throws<OperationCanceledException>(() => game.Export(temp.FullName, cancel.Token, options));
            Assert.Empty(temp.GetFiles("*.partial"));
            Assert.Equal(2, temp.GetFiles("*.mkv").Length);
        }
        finally { temp.Delete(true); }
    }

    [Theory]
    [InlineData(400)]
    [InlineData(200)]
    public void OneCropIncludesLateEdgesAndExcludesTheWatermark(int height)
    {
        using var output = new MemoryStream();
        int passes = 0;
        int top = height / 10, bottom = height / 2 - 1;
        var settings = new LongplayVideoOptions(TitleCard: false, Statistics: false);
        int checks = LongplayVideo.Export(output, 640, height, new(settings), Assisted, default, 3,
            () => new LightweightA500Machine(new()), (_, sink) =>
            {
                passes++;
                var pixels = sink!.Pixels;
                // Leading black field with opaque alpha, then a late, almost black HUD pixel.
                pixels.AsSpan(0, 640 * height).Fill(unchecked((int)0xFF000000));
                sink.Write(Audio);
                pixels[top * 640 + 300] = 0xFF0000;
                sink.Write(Audio);
                pixels[bottom * 640 + 619] = 0x000001;
                sink.Write(Audio);
                return 7;
            });
        Assert.Equal(2, passes);
        Assert.Equal(7, checks);
        var packets = Packets(output.ToArray());
        Assert.Equal(3, packets.Count);
        for (int i = 0; i < packets.Count; i++)
        {
            Assert.Equal(200L * i, packets[i].Time);
            Assert.Equal(Audio, packets[i].Pcm);
            using var image = SKBitmap.Decode(packets[i].Png);
            Assert.Equal(height + height * 26 / 400, image.Height);
            Assert.Equal(SKColors.Black, image.GetPixel(0, top - 1));
            Assert.Equal(i == 0 ? SKColors.Black : SKColors.Red, image.GetPixel(0, top));
            Assert.Equal(i == 0 ? SKColors.Black : SKColors.Red, image.GetPixel(1, top + 1));
            Assert.Equal(i == 2 ? new SKColor(0, 0, 1) : SKColors.Black, image.GetPixel(639, height - top - 1));
            Assert.Contains(image.Pixels.Skip(640 * height), p => p != SKColors.Black);
        }
    }

    [Theory]
    [InlineData(0, 2, 0, 40)]
    [InlineData(1, 2, 160, 120)]
    [InlineData(2, 1, 300, 40)]
    public void FramingWorksIndependentlyOfCardsAndWatermark(int mode, int passes, int left, int top)
    {
        using var output = new MemoryStream();
        var options = new LongplayVideoOptions(LongplayVideoMode.All, Watermark: false, TitleCard: false,
            Statistics: false, Framing: (PictureFraming)mode);
        int count = 0;
        LongplayVideo.Export(output, 640, 400, new(options), Assisted with { Requests = 0 }, default, 1,
            () => new LightweightA500Machine(new()), (_, sink) =>
            {
                count++;
                sink!.Pixels[40 * 640 + 300] = 0xFFFFFF;
                sink.Pixels[199 * 640 + 619] = 0xFFFFFF;
                sink.Write(Audio);
                return 1;
            });
        Assert.Equal(passes, count);
        using var image = SKBitmap.Decode(Assert.Single(Packets(output.ToArray())).Png);
        Assert.Equal(400, image.Height);
        Assert.Equal(SKColors.White, image.GetPixel(left, top));
        Assert.Equal(SKColors.Black, image.GetPixel(left, top - 1));
        Assert.Equal(SKColors.Black, image.GetPixel(left + 2, top));
    }

    [Fact]
    public void OffCentreGameplayFillsFrameDespiteWideTitleFlashAndScores()
    {
        var crop = new LongplayFraming(640, 400, PictureFraming.CropAndCentre);
        Array.Fill(crop.Pixels, 0xFFFFFF);
        for (int i = 0; i < 10; i++) crop.Write(Audio);
        crop.BeginGameplay();
        crop.Write(Audio); // One full-screen flash.
        Array.Clear(crop.Pixels);
        for (int y = 52; y < 304; y++)
            crop.Pixels.AsSpan(y * 640 + 182, 448).Fill(0x0000FF);
        crop.Pixels[52 * 640 + 182] = 0x00FF00;
        crop.Pixels[303 * 640 + 629] = 0xFF0000;
        for (int i = 0; i < 99; i++) crop.Write(Audio);
        crop.EndGameplay();
        var play = (int[])crop.Pixels.Clone();
        crop.Pixels[0] = 0xFFFFFF;
        for (int i = 0; i < 10; i++) crop.Write(Audio);

        using var output = new MemoryStream();
        var options = new LongplayVideoOptions(TitleCard: false, Statistics: false);
        using (var video = new LongplayVideo(output, 640, 400, 50, new(options), Assisted, default, crop.BuildMap()))
        {
            play.CopyTo(video.Pixels, 0);
            video.Write(Audio);
            crop.Pixels.CopyTo(video.Pixels, 0);
            video.Write(Audio);
            video.Finish(1, 2);
        }
        var packets = Packets(output.ToArray());
        using var game = SKBitmap.Decode(packets[0].Png);
        Assert.Equal(SKColors.Black, game.GetPixel(0, 19));
        Assert.Equal(SKColors.Lime, game.GetPixel(0, 20));
        Assert.Equal(SKColors.Red, game.GetPixel(639, 379));
        Assert.Equal(SKColors.Black, game.GetPixel(639, 380));
        using var scores = SKBitmap.Decode(packets[1].Png);
        Assert.Equal(SKColors.White, scores.GetPixel(0, 0));
        Assert.Equal(SKColors.Red, scores.GetPixel(629, 303));
        Assert.Contains(scores.Pixels.Skip(640 * 400), p => p != SKColors.Black);
        Assert.All(packets, packet => Assert.Equal(Audio, packet.Pcm));
    }

    [Fact]
    public void BlankAndFullFramesKeepOriginalSamples()
    {
        var crop = new LongplayFraming(640, 400, PictureFraming.CropAndCentre);
        crop.Write(Audio);
        Assert.Null(crop.BuildMap());
        crop.Pixels[639] = 0x111111;
        crop.Write(Audio);
        crop.Pixels[^640] = 0x111111;
        crop.Write(Audio);
        Assert.Null(crop.BuildMap());
    }

    [Fact]
    public void CancellingTheScanLeavesTheStreamUntouched()
    {
        using var cancel = new CancellationTokenSource();
        using var output = new MemoryStream();
        Assert.Throws<OperationCanceledException>(() => LongplayVideo.Export(output, 640, 400,
            new(new()), Assisted, cancel.Token, 1, () => new LightweightA500Machine(new()), (_, sink) =>
            {
                sink!.Write(Audio);
                cancel.Cancel();
                return 1;
            }));
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void CleanAndManualExportsSkipMeasurementAndMatchOriginalVideo()
    {
        byte[] Export(LongplayVideoMode mode, LongplayVideoInfo info, PictureFraming framing)
        {
            using var output = new MemoryStream();
            int count = 0;
            var options = new LongplayVideoOptions(mode, Watermark: false, TitleCard: false, Statistics: false, Framing: framing);
            LongplayVideo.Export(output, 640, 400, new(options), info, default, 1,
                () => new LightweightA500Machine(new()), (_, sink) =>
                {
                    count++;
                    sink!.Pixels[1] = 0xFFFFFF;
                    sink.Write(Audio);
                    return 1;
                });
            Assert.Equal(1, count);
            return output.ToArray();
        }

        var original = Export(LongplayVideoMode.All, Assisted, PictureFraming.Original);
        Assert.Equal(original, Export(LongplayVideoMode.Clean, Assisted, PictureFraming.CropAndCentre));
        Assert.Equal(original, Export(LongplayVideoMode.AiOnly, Assisted with { Requests = 0 }, PictureFraming.Centre));
    }

    private static byte[] Encode(LongplayVideoOptions options, LongplayVideoInfo info, int height = 400, double hz = 50)
    {
        using var output = new MemoryStream();
        using (var video = new LongplayVideo(output, 640, height, hz, new(options, "Rainbow Islands"), info, default))
        {
            video.Pixels.AsSpan(0, 640 * height).Fill(0x123456);
            video.Write(Audio);
            video.Finish(28, 67000);
        }
        return output.ToArray();
    }

    private sealed record Packet(long Time, byte[] Png, byte[] Pcm);

    // Walk the actual Matroska clusters, skipping encoded payloads by
    // length so pixel or audio content cannot be mistaken for a block.
    private static List<Packet> Packets(ReadOnlySpan<byte> file)
    {
        var result = new List<Packet>();
        ReadOnlySpan<byte> cluster = [0x1F, 0x43, 0xB6, 0x75];
        int offset = file.IndexOf(cluster);
        Assert.True(offset > 0);
        while (file[offset..].StartsWith(cluster))
        {
            var body = Element(file[offset..], 4);
            var timestamp = BinaryPrimitives.ReadInt64BigEndian(body[2..]);
            var group = Element(body[10..], 1);
            var video = Element(group, 1);
            var audio = Element(body[(19 + group.Length)..], 1);
            result.Add(new(timestamp, video[4..].ToArray(), audio[4..].ToArray()));
            offset += body.Length + 12;
        }
        return result;

        static ReadOnlySpan<byte> Element(ReadOnlySpan<byte> data, int idSize)
        {
            long length = BinaryPrimitives.ReadInt64BigEndian(data[idSize..]) & 0x00FFFFFFFFFFFFFF;
            return data.Slice(idSize + 8, checked((int)length));
        }
    }
}

public sealed partial class LaunchWorkflowTests
{
    [Fact]
    public Task LongplayVideoPreferencesRoundTripWithoutStoringTheTitle() => Ui(() =>
    {
        var session = new CopperScreenRecentSession(_root);
        var panel = MainWindow.VideoExportSettings(session.VideoOptions, out var snapshot);
        var window = new Window { Width = 660, Height = 750, Content = panel };
        try
        {
            panel.IsExpanded = true;
            window.Show();
            Assert.Equal(new LongplayVideoOptions(), snapshot().Options);
            Named<ComboBox>(window, "Video presentation").SelectedIndex = 1;
            Named<ComboBox>(window, "Picture framing").SelectedItem = "Centre only";
            Named<ComboBox>(window, "Watermark position").SelectedItem = "Top left";
            Named<NumericUpDown>(window, "Opacity (%)").Value = 55;
            Named<TextBox>(window, "Game title").Text = "Public title";
            Named<NumericUpDown>(window, "Opening seconds").Value = 4;
            Named<NumericUpDown>(window, "Ending seconds").Value = 7;
            Named<CheckBox>(window, "Ending statistics").IsChecked = false;
            var value = snapshot();
            Assert.Equal("Public title", value.Title);
            Assert.Equal(new LongplayVideoOptions(LongplayVideoMode.All, Statistics: false,
                Position: WatermarkPosition.TopLeft, Opacity: 55, TitleSeconds: 4, StatisticsSeconds: 7, Framing: PictureFraming.Centre), value.Options);
            Assert.True(session.RememberLongplayVideo(value.Options));
            Assert.Equal(value.Options, new CopperScreenRecentSession(_root).VideoOptions);
            Assert.DoesNotContain("Public title", File.ReadAllText(Path.Combine(_root, "recent-session.json")));
            Capture(window, "longplay-video-settings");
            Named<ComboBox>(window, "Video presentation").SelectedIndex = 2;
            Assert.Equal(LongplayVideoMode.Clean, snapshot().Options.Mode);
        }
        finally { window.Close(); }
    });
}
