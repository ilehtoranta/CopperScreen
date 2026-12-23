using CopperPlay;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class ProgressMeasurementTests
{
    [Fact]
    public void CompleteGaugeIsAvailableEvenWithoutNumericReadings()
    {
        const int width=CopperScreenGameLongplay.Width;
        static int[] Gauge(int fill)
        {
            var pixels=new int[width*20];
            for(int y=3;y<=9;y++)
                for(int x=5;x<=35;x++)
                    pixels[y*width+x]=y is 3 or 9 || x is 5 or 35 ? 1 : x<=5+fill ? 2 : 0;
            return pixels;
        }
        InputSegment input=new(["x"],10,0,0);
        var trial=InteractionTrial.Run(input,input,steps=>
            [Gauge(4),Gauge(4),Gauge(steps[1].Held.Length>0 ? 9 : 4)]);
        var field=Assert.Single(CopperScreenGameLongplay.Instruments(trial,[]));
        Assert.Equal(9,field.Values[11]);
        // Textured background visible through the unfilled part of the gauge.
        for(int y=4;y<9;y++) trial.Frames[3][2][y*width+20]=y;
        var tracked=Assert.Single(CopperScreenGameLongplay.Instruments(trial,[]));
        Assert.Equal(field.Values,tracked.Values);
        trial.Frames[3][2]=new int[width*20];
        Assert.Empty(CopperScreenGameLongplay.Instruments(trial,[]));
    }

    [Fact]
    public void UsesOriginalInstrumentValuesAndRejectsSharedTrendsAndConflicts()
    {
        InputSegment input=new(["x"],10,0,0);
        InteractionTrial trial=new(input,input,[10,20,44],
            [[[0],[1],[2]],[[3],[4],[5]],[[0],[7],[8]],[[3],[10],[11]]]);
        double[] readings=[4,4,4,4,3,2,4,4,4,4,3,2];
        CopperScreenGameLongplay.Instrument[] fields=[new("number",3,5,readings)];
        CopperScreenGameLongplay.Reading proxy=new("amount",-1,false,1,[]);
        var best=CopperScreenGameLongplay.SelectReading(trial,fields,
            [new("shared",1,true,0,[4,3,2,4,3,2,4,3,2,4,3,2]),new("missing",1,true,0,new double[12]),proxy]);
        Assert.Same(readings,best!.Values);
        Assert.Equal(-1,best.Direction);
        Assert.Null(CopperScreenGameLongplay.SelectReading(trial,fields,[proxy,proxy with {Direction=1}]));
        Assert.Null(CopperScreenGameLongplay.SelectReading(trial,fields,
            [proxy with {Instrument=2},proxy with {Values=readings},proxy with {Instrument=0}]));
        Assert.True(CopperScreenGameLongplay.SelectReading(trial,fields,
            [proxy,new("event",1,true,0,[0,0,0,0,0,0,0,0,0,0,0,1])])!.Direct);
    }
}
