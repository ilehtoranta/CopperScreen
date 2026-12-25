using CopperScreen;

namespace CopperScreen.Tests;

public sealed class StreamingOutputTests
{
    [Fact]
    public void SavedPoliciesUseOnlySupportedOutputModes()
    {
        var pal = CopperScreenStartupOptions.Parse(["--profile", "default"], AppContext.BaseDirectory);
        var ntsc = CopperScreenStartupOptions.Parse(["--profile", "lightweight-a500-ntsc-kickstart13"], AppContext.BaseDirectory);
        var aga = CopperScreenStartupOptions.Parse(["--profile", "a1200-aga-pal"], AppContext.BaseDirectory);
        var windows = new StreamingLaunch(StreamingHost.Sunshine, null, null, false, false);
        var linux = new StreamingLaunch(StreamingHost.Wolf, null, null, false, true);
        Assert.Equal((10, false, false, false), windows.Resolve(pal, default));
        Assert.Equal((10, false, false, true), linux.Resolve(pal, default));
        Assert.Equal((2, false, true, true), windows.Resolve(ntsc, new(true, 2, StreamingVideo.DisplaySync)));
        Assert.Equal((2, false, false, true), windows.Resolve(pal, new(true, 2, StreamingVideo.DisplaySync)));
        Assert.Equal((3, true, false, true), windows.Resolve(pal, new(true, 3, StreamingVideo.Latest)));
        Assert.Equal((4, false, false, true), windows.Resolve(pal, new(true, 4, StreamingVideo.Latest)));
        Assert.Equal((7, true, false, true), linux.Resolve(pal, new(true, 7, StreamingVideo.Latest)));
        Assert.Equal((10, false, false, true), linux.Resolve(aga, new(true, 4, StreamingVideo.Latest)));
        Assert.Equal((10, false, false, false), default(StreamingLaunch).Resolve(ntsc, new(true, 2, StreamingVideo.DisplaySync)));
    }

    [Fact]
    public void LauncherOverridesReplaceTheEntireSavedPolicy()
    {
        var pal = CopperScreenStartupOptions.Parse(["--profile", "default"], AppContext.BaseDirectory);
        var windows = new StreamingLaunch(StreamingHost.Sunshine, "3", null, true, false);
        var linux = new StreamingLaunch(StreamingHost.Wolf, null, "1", true, true);
        Assert.Equal((3, false, false, true), windows.Resolve(pal, new(true, 2, StreamingVideo.Latest)));
        Assert.Equal((10, true, false, true), linux.Resolve(pal, new(true, 4, StreamingVideo.Queued)));
    }
}
