using CopperScreen;

namespace CopperScreen.Tests;

public sealed class LongplayCounterTests
{
    [Theory]
    [InlineData(1,false)]
    [InlineData(2,true)]
    [InlineData(3,false)]
    public void ReadsDecimalSpritesInEitherPolarity(int scale, bool inverse)
    {
        string[] lines = [
            "111 010 111 111 101 111 111 111 111 111",
            "101 110 001 001 101 100 100 001 101 101",
            "101 010 111 111 111 111 111 010 111 111",
            "101 010 100 001 001 001 101 010 101 001",
            "111 111 111 111 001 111 111 010 111 111"];
        int width = 17 + lines[0].Length * scale, height = 13 + lines.Length * scale;
        int[] pixels = new int[width*height];
        for (int y=0;y<5*scale;y++)
        for (int x=0;x<lines[0].Length*scale;x++)
            if (lines[y/scale][x/scale]=='1') pixels[(y+4)*width+11+x]=0xffffff;
        if (inverse) for (int i=0;i<pixels.Length;i++) pixels[i] ^= 0xffffff;
        var reading = Assert.Single(LongplayNumbers.Read(pixels,width,height));
        Assert.Equal("0123456789",reading.Digits);
        Assert.Equal(123456789,reading.Value);
    }

    private static ScreenNumber N(string digits,int x=20) => new(x,10,12,10,digits,95);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UpperStrokeFringeDoesNotDropLeadingDigit(bool inverse)
    {
        string[] lines = [
            ".#####...####.",
            "#######.######",
            "##...##.##..##",
            "..#..##.##..##",
            "....##..##..##",
            "...###..##..##",
            ".....##.##..##",
            "##...##.##..##",
            "#######.######",
            ".#####...####."];
        var pixels = string.Concat(lines).Select(c => (c == '#') != inverse ? 0xffffff : 0).ToArray();
        var reading = Assert.Single(LongplayNumbers.Read(pixels,lines[0].Length,lines.Length));
        Assert.Equal("30",reading.Digits);
        Assert.True(reading.Quality >= 80);
    }

    [Fact]
    public void CounterDoesNotBridgeMissesOrFollowADifferentRegion()
    {
        var t = new LongplayCounters();
        Assert.Empty(t.Update([N("41")]));
        var first = Assert.Single(t.Update([N("40",21),N("90",70)]));
        Assert.Equal(-1,first.Delta);
        Assert.Empty(t.Update([N("39") with { Quality=45 }]));
        var resumed = Assert.Single(t.Update([N("37")]));
        Assert.Null(resumed.Delta);
        Assert.Equal(first.Id,resumed.Id);
        Assert.Empty(t.Update([N("7")]));
        Assert.Empty(t.Update([]));
        Assert.Empty(t.Update([]));
        Assert.Empty(t.Update([N("32")]));
    }

    [Fact]
    public void ClippedSuffixCannotBecomeAnIndependentCounter()
    {
        var t = new LongplayCounters();
        t.Update([N("89")]);
        Assert.Empty(t.Update([N("9",26) with { Width=6 }]));
        Assert.Empty(t.Update([N("8",26) with { Width=6 }]));
        Assert.Null(Assert.Single(t.Update([N("87")])).Delta);
    }

    [Fact]
    public void RejectsBlankAndInvalidRasters()
    {
        Assert.Empty(LongplayNumbers.Read(new int[400],20,20));
        Assert.Throws<ArgumentException>(() => LongplayNumbers.Read(new int[400],20,21));
    }

    [Fact]
    public void RequiresRepeatedDifferenceAgainstMatchedControl()
    {
        var e = Assert.Single(LongplayCounters.Compare([N("07")],[N("05")],[N("04")],[N("06")],[N("05")]));
        Assert.Equal(-1,e.Difference);
        Assert.Empty(LongplayCounters.Compare([N("07")],[N("05")],[N("04")],[N("05")],[N("04")]));
        Assert.Empty(LongplayCounters.Compare([N("07")],[N("05")],[N("04")],[N("05")],[N("05")]));
        Assert.Empty(LongplayCounters.Compare([N("07")],[],[N("04")],[N("06")],[N("05")]));
    }
}
