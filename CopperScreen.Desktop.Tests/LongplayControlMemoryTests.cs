using CopperScreen;

namespace CopperScreen.Tests;

public sealed class LongplayControlMemoryTests
{
    private static ControlMemory Reading => new("mouse","left",new(24,38),new(60,40),
        "OPEN",false,-1,20,5,1,2,"A panel appeared.");

    [Fact]
    public void ConflictsSuppressLabelsAndKeepCheckerEvidence()
    {
        var current = Reading with { StatusWord=null,Rejected=0,LastObservation=null };
        Assert.Equal(Reading,current.Merge(Reading));
        var conflict = (current with { StatusWord="CLOSE" }).Merge(Reading);
        Assert.True(conflict.ConflictingWords);
        Assert.Null(conflict.StatusWord);
        Assert.Null(Reading.Merge(conflict).StatusWord);
        Assert.Equal(Reading.LastObservation,conflict.LastObservation);
        Assert.True(ControlMemory.Valid([conflict]));
    }

    [Fact]
    public void MeaningRequiresTheSameControlAndAffectedCounter()
    {
        Assert.True(Reading.Matches(new(25,37),new(61,41,"08","07","08")));
        Assert.False(Reading.Matches(new(24,38),new(90,41,"08","07","08")));
        Assert.False(Reading.SameControl(Reading with { Control="right" }));
        Assert.False(Reading.SameControl(Reading with { Aim=new(35,38) }));
        Assert.False(Reading.SameControl(Reading with { Counter=null }));
    }

    [Fact]
    public void TargetEffectsExcludeDistantChangesAndEitherControlAlone()
    {
        const int width=CopperScreenGameLongplay.Width;
        var empty=new int[width*CopperScreenGameLongplay.Height];
        var mid=empty.ToArray();
        var end=empty.ToArray();
        var single=empty.ToArray();
        int centre=width*150+120;
        mid[centre]=end[centre]=1;
        mid[centre+1]=1;
        mid[centre+2]=end[centre+2]=single[centre+2]=1;
        mid[centre+100]=end[centre+100]=1;
        var evidence=ControlMemory.Observe(new(24,38),new(120,150),new(60,40,"10","09","10"),
            (empty,mid,end),(empty,single,single),(empty,empty,empty));
        Assert.Equal(1,evidence.StablePixels);
        Assert.Equal(1,evidence.ChangingPixels);
        Assert.Equal(-1,evidence.CounterDelta);
        Assert.Null(evidence.StatusWord);
    }

    [Fact]
    public void RejectsMalformedOrUnboundedMemoryAndAllowsOlderJournals()
    {
        Assert.True(ControlMemory.Valid(null));
        Assert.False(ControlMemory.Valid([Reading with { StatusWord="raw text!" }]));
        Assert.False(ControlMemory.Valid([Reading with { Aim=new(-1,40) }]));
        Assert.False(ControlMemory.Valid([Reading with { ConflictingWords=true }]));
        Assert.False(ControlMemory.Valid([Reading with { Rejected=-1 }]));
        Assert.False(ControlMemory.Valid(Enumerable.Repeat(Reading,ControlMemory.Limit+1).ToArray()));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ReadsUnfamiliarBitmapTextAndIgnoresUnchangedLabels(int scale)
    {
        int[][] letters = [[14,17,17,17,17,17,14],[30,17,17,30,16,16,16],
            [31,16,16,30,16,16,31],[17,25,25,21,19,19,17]];
        const int width=CopperScreenGameLongplay.Width,height=CopperScreenGameLongplay.Height;
        int[] pixels = new int[width*height], blank = new int[width*height];
        for (int i=0;i<letters.Length;i++)
        for (int y=0;y<7*scale;y++)
        for (int x=0;x<5*scale;x++)
            if ((letters[i][y/scale] & (16 >> (x/scale))) != 0)
                pixels[(y+2)*width+(6*i+1)*scale+x]=0xd04060;
        Assert.Equal("OPEN",Assert.Single(LongplayWords.Changed(pixels,blank,width,height)));
        Assert.Empty(LongplayWords.Changed(pixels,pixels,width,height));
        var activation=new HashSet<string>();
        var effects=CopperScreenGameLongplay.Episode.Measure(blank,[blank,pixels,pixels],
            [blank,blank,blank],activation);
        Assert.Contains("label OPEN",activation);
        Assert.Empty(effects);
        Assert.Empty(CopperScreenGameLongplay.Episode.Measure(blank,[blank,blank,blank],
            [blank,pixels,pixels],[]));
        var observation = ControlMemory.Direct(new("key","Space",5),null,20,pixels,blank,pixels,pixels);
        Assert.Null(observation.StatusWord);
        Assert.True(ControlMemory.Valid([observation]));
    }
}
