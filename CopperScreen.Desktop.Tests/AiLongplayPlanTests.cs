using CopperMod.Amiga.Lightweight;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class AiLongplayPlanTests
{
    [Theory]
    [InlineData("Pelaa lemmingsiä fun-vaikeustasolla kentät 1-3 ja tee siitä video", false, 1, 3, 1, null)]
    [InlineData("Lemmings Fun 1–3, video from Fun 2 and guide from Fun 3", false, 1, 3, 2, 3)]
    [InlineData("Jatka Lemmingsiä nykyisestä Fun 2–3, video kentästä 2 ja ohjeet kentästä 3", true, 2, 3, 2, 3)]
    [InlineData("Continue Lemmings Fun 1 and make a guide", true, 1, 1, null, 1)]
    [InlineData("Lemmings, video from Fun 2", false, 1, 3, 2, null)]
    [InlineData("Continue Lemmings Fun 2–3, video from here", true, 2, 3, 2, null)]
    public void InterpretsThePlayableRangeAndEachOutputStartIndependently(
        string text, bool current, int first, int last, int? video, int? guide)
    {
        Assert.True(LongplayPlan.TryParse(text, out var plan, out var reason), reason);
        Assert.Equal(new LongplayPlan(current, first, last, video, guide), plan);
    }

    [Theory]
    [InlineData("Play Lotus 2 and make a video")]
    [InlineData("Lemmings Mayhem 1–3, make a video")]
    [InlineData("Continue Lemmings and reset the machine, Fun 1–3")]
    [InlineData("Continue Lemmings, make a guide from Fun 2")]
    [InlineData("Lemmings Fun 1–3, video from Fun 5")]
    [InlineData("Lemmings Fun 4–9, make a video")]
    [InlineData("Lemmings Fun 1–3, video from 00:25")]
    [InlineData("Lemmings Fun 1–3, guide from the end credits")]
    public void RejectsUnsupportedOrAmbiguousRequests(string text)
        => Assert.False(LongplayPlan.TryParse(text, out _, out _));

    internal static void Boot(LightweightA500Machine machine, LongplayMedia media, int fields)
    {
        machine.LoadKickstart(media.Rom.AsSpan(524288));
        machine.LoadExtensionRom(media.Rom.AsSpan(0, 524288));
        machine.Reset();
        machine.MountDisk(0, media.First, "lemmings1.adf");
        var boot = (LongplayInput[])typeof(CopperScreenLemmingsLongplay)
            .GetMethod("BootInputs", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .Invoke(null, null)!;
        int next = 0;
        for (int field = 0; field < fields; field++)
        {
            if (next < boot.Length && boot[next].Frame == field)
            {
                var e = boot[next++];
                if (e.EjectAdf) machine.EjectAdf(0);
                if (e.AdfPath != null) machine.MountDisk(0, media.Second, "lemmings2.adf");
                machine.SetDriveWriteProtected(0, true);
                machine.SubmitInput(new(0, 0, (byte)e.MouseButtons, (short)e.MouseDeltaX, (short)e.MouseDeltaY, 0));
            }
            machine.ExecuteFrame();
        }
        Assert.Equal(fields == 13850 ? boot.Length : boot.Count(e => e.Frame < fields), next);
    }

    internal static LightweightA500Machine NewGuest() => new(new()
    {
        FramebufferWidth = 908, AgnusModel = LightweightAgnusModel.Mos8371,
        DeniseModel = LightweightDeniseModel.Mos8362, ChipRamBytes = 524288, SlowRamBytes = 524288,
        FloppyDriveCount = 1, RtcEnabled = false, ClearChipRamOnPowerUp = true
    });

    internal static LongplayMedia ReadMedia() => LongplayMedia.Load(
        Environment.GetEnvironmentVariable("COPPERSCREEN_LONGPLAY_DISK1")!,
        Environment.GetEnvironmentVariable("COPPERSCREEN_LONGPLAY_DISK2")!,
        Environment.GetEnvironmentVariable("COPPERSCREEN_LONGPLAY_ROM"));

    [OriginMediaFact]
    public void PlaysFromACopyWithoutResettingTheActiveGuestAndExportsOnlyTheGuide()
    {
        var media = ReadMedia();
        using var machine = NewGuest();
        Boot(machine, media, 13850);
        var capture = CopperScreenLemmingsLongplay.CaptureOrigin(machine);
        var origin = new LongplayOrigin(capture.State, 160, 100);
        var folder = Directory.CreateTempSubdirectory("copperscreen-plan-test-");
        try
        {
            string checkpoint = Path.Combine(folder.FullName, "copy.longplay.json");
            var budget = new LongplayBudget();
            var plan = new LongplayPlan(true, 1, 1, null, 1);
            using var stop = new CancellationTokenSource();
            Assert.ThrowsAny<OperationCanceledException>(() => new CopperScreenLemmingsLongplay(media).Run(
                folder.FullName, checkpoint, null, budget,
                (o, _) =>
                {
                    if (o.Field == 0) return Task.FromResult(new[] { new LongplayAction("skill", "digger", 120, 68, 0, 360) });
                    stop.Cancel();
                    throw new OperationCanceledException(stop.Token);
                }, _ => { }, () => false, (_, _) => throw new InvalidOperationException(), stop.Token,
                requested: plan, liveOrigin: origin));
            var saved = LongplaySave.Read(checkpoint);
            Assert.Equal(388, saved.Field);
            Assert.Equal(origin.Digest, saved.OriginDigest);
            var result = new CopperScreenLemmingsLongplay(media).Run(
                folder.FullName, checkpoint, saved, budget, (o, _) =>
                {
                    Assert.Equal(388, o.Field);
                    return Task.FromResult(new[] { new LongplayAction("wait", "", 0, 0, 0, 1500) });
                }, _ => { }, () => false, (p, _) =>
                {
                    Assert.True(p.CanUseAi);
                    return Task.FromResult(new LongplayChoice(UseAi: true));
                }, default);
            Assert.Equal(2, result.Checks);
            Assert.Empty(result.Video);
            Assert.EndsWith(".relative-input.json", result.Replay);
            Assert.NotNull(result.Guide);
            var guide = File.ReadAllText(result.Guide);
            Assert.Contains("Starts from the saved copy", guide);
            Assert.Contains("## Fun 1", guide);
            Assert.Contains("**digger**", guide);
            Assert.DoesNotContain("## Fun 2", guide);
            Assert.Equal(13850L, machine.CompletedFrames);
            Assert.Equal(capture.Preview, CopperScreenLemmingsLongplay.CaptureOrigin(machine).Preview);
        }
        finally { folder.Delete(recursive: true); }
    }

    internal sealed class OriginMediaFactAttribute : FactAttribute
    {
        public OriginMediaFactAttribute()
        {
            if (!File.Exists(Environment.GetEnvironmentVariable("COPPERSCREEN_LONGPLAY_DISK1")) ||
                !File.Exists(Environment.GetEnvironmentVariable("COPPERSCREEN_LONGPLAY_DISK2")))
                Skip = "Qualified Lemmings ADFs and bundled or supplied CopperStart Full firmware are required.";
        }
    }
}
