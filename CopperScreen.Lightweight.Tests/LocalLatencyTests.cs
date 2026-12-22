using CopperScreen;

namespace CopperScreen.Tests;

public sealed class LocalLatencyTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(10)]
    public void RefillNeverExceedsSelectedCapacity(int capacity)
    {
        for (int queued = 0; queued <= capacity + 2; queued++)
        {
            int fill = CopperScreenRuntime.CalculateFramesToRender(queued, true, capacity);
            Assert.InRange(fill, 0, Math.Max(0, capacity - queued));
            Assert.Equal(queued >= capacity, fill == 0);
        }
    }

    [Theory]
    [InlineData("default", true)]
    [InlineData("lightweight-a500-ntsc-kickstart13", true)]
    [InlineData("a1200-aga-pal", false)]
    public void StreamingTakesPriorityOverLocalPreferencesAndOverrides(string profile, bool eligible)
    {
        var saved = CopperScreenStartupOptions.Parse(["--profile", profile], AppContext.BaseDirectory);
        var forced = CopperScreenStartupOptions.Parse(["--profile", profile, "--latency-mode", "low"], AppContext.BaseDirectory);
        Assert.Equal(eligible, CopperScreenRuntime.UseLocalLowLatency(saved, true, false));
        Assert.False(CopperScreenRuntime.UseLocalLowLatency(saved, true, true));
        Assert.False(CopperScreenRuntime.UseLocalLowLatency(forced, false, true));
        Assert.Equal(eligible, CopperScreenRuntime.UseLocalLowLatency(forced, false, false));
    }

    [Fact]
    public void PausedSilenceDoesNotTriggerFallback()
    {
        var queue = new MiniaudioSampleQueue(4, 10);
        queue.Dequeue(new float[4], expectAudio: false);
        Assert.False(queue.Starved);
        Assert.True(queue.TryEnqueue(new float[] { 1, 2, 3, 4 }));
        var samples = new float[6];
        queue.Dequeue(samples);
        Assert.True(queue.Starved);
        Assert.Equal(new float[] { 1, 2, 3, 4, 0, 0 }, samples);
    }

    [Fact]
    public void ModePersistsIndependentlyOfMachineAndCanBeOverridden()
    {
        string root = Directory.CreateTempSubdirectory("local-input-").FullName;
        try
        {
            var history = new CopperScreenRecentSession(root);
            Assert.False(history.LowLatency);
            history.LowLatency = true;
            history.Save(null, 80, false);
            Assert.True(new CopperScreenRecentSession(root).LowLatency);
            CopperScreenStartupOptions Parse(params string[] args) =>
                CopperScreenStartupOptions.Parse(args, AppContext.BaseDirectory, userDataDirectory: root);
            Assert.Null(Parse().LowLatencyOverride);
            Assert.False(Parse("--latency-mode", "standard").LowLatencyOverride);
            Assert.True(Parse("--latency-mode", "low").LowLatencyOverride);
            Assert.Contains("latency-mode", Parse("--latency-mode", "fast").Error);
        }
        finally { Directory.Delete(root, true); }
    }
}
