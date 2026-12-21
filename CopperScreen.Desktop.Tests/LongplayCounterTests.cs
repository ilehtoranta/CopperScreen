using CopperScreen;

namespace CopperScreen.Tests;

public sealed class LongplayCounterTests
{
    [Fact]
    public void EpisodeRecordsDelayedCounterChangeAsActivationOnly()
    {
        const int width=CopperScreenGameLongplay.Width;
        static int[] Display(string[] glyph)
        {
            var pixels=new int[width*CopperScreenGameLongplay.Height];
            for(int y=0;y<15;y++)
            for(int x=0;x<9;x++)
                if(glyph[y/3][x/3]=='1') pixels[(y+60)*width+120+x]=0xffffff;
            return pixels;
        }
        var before=Display(["111","101","101","101","111"]);
        var changed=Display(["111","001","111","100","111"]);
        var labels=new HashSet<string>();
        var effects=CopperScreenGameLongplay.Episode.Measure(before,
            [before,changed,changed],[before,before,before],labels);
        Assert.Contains(labels,s=>s.StartsWith("counter ") && s.EndsWith("+2"));
        Assert.Empty(effects);

        // A shape resembling a digit in only one sample must not mask
        // a persistent change underneath it.
        var empty=new int[before.Length];
        var block=new int[before.Length];
        for(int y=60;y<63;y++) Array.Fill(block,0xffffff,y*width+120,9);
        Assert.Contains("structure",CopperScreenGameLongplay.Episode.Measure(empty,
            [empty,changed,block],[empty,empty,empty],[]));
    }

    [Fact]
    public void NumberLandmarksUseAbsolutePointerCoordinates()
    {
        var pointer = new LongplayPointer(454,312,new(50,90),[]);
        Assert.Equal(new LongplayPoint(227,156),pointer.NumberCentre(new(310,194,20,12,"42",93)));
    }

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
    [InlineData(true)]
    [InlineData(false)]
    public void ReadsSpacedNarrowOnes(bool inverse)
    {
        var pixels = new int[24*22];
        for (int y=0;y<18;y++)
        foreach (int left in new[] { 3, 15 })
        for (int x=y<3 ? 0 : 2;x<5;x++)
            pixels[(y+2)*24+left+x] = 0xffffff;
        if (inverse) for (int i=0;i<pixels.Length;i++) pixels[i] ^= 0xffffff;
        Assert.Equal("11",Assert.Single(LongplayNumbers.Read(pixels,24,22)).Digits);
    }

    [Fact]
    public void ReadsTouchingDigitsWithoutCountingTheirInteriorOrBorder()
    {
        string[] lines = [
            ".###.#####",
            "##########",
            "##..#...##",
            "##..#...##",
            "##..#..###",
            "##..#..###",
            "##..#...##",
            "##..#...##",
            "##########",
            ".###.#####"];
        int[] pixels = new int[32*20];
        for (int y=0;y<lines.Length;y++)
        for (int x=0;x<lines[y].Length;x++)
            if (lines[y][x]=='#') pixels[(y+5)*32+x+2]=0xffffff;
        for (int y=0;y<20;y++) Array.Fill(pixels,0xffffff,y*32+24,4);
        Assert.Equal("03",Assert.Single(LongplayNumbers.Read(pixels,32,20)).Digits);
    }

    [Fact]
    public void TracksCentredOneAndLeftAlignedDecimalGrowth()
    {
        var t = new LongplayCounters();
        ScreenNumber Cell(string s,int x,int width) => new(x,6,width,18,s,95);
        t.Update([Cell("1",22,5),Cell("99",60,20)]);
        var changed = t.Update([Cell("2",20,10),Cell("100",61,29),Cell("1",110,5)]);
        Assert.Equal(1, Assert.Single(changed,c => c.Number.X == 20).Delta);
        Assert.Equal(1, Assert.Single(changed,c => c.Number.X == 61).Delta);
        Assert.Empty(t.Update([Cell("18",110,16)]));
    }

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
