using CopperScreen;

namespace CopperScreen.Tests;

public class ColdCounterTests
{
    [Fact]
    public void ReadsWideZeroesAndDiagonalFootAsOneRun()
    {
        string[] zero=["...####...","..##..##..",".##....##.","##......##","##......##",
            "##......##",".##....##.","..##..##..","...####..."];
        string[] two=["..######..","###....###","##......##",".......###","....#####.",
            "...####...","#####.....","###.......","##########"];
        const int width=64,height=32;
        var pixels=new int[width*height];
        int left=8;
        foreach(var glyph in new[]{two,zero,zero})
        {
            for(int y=0;y<glyph.Length;y++)
            for(int x=0;x<glyph[y].Length;x++)
                if(glyph[y][x]=='#') pixels[(y+7)*width+left+x]=0xffffff;
            left+=12;
        }
        Assert.Contains(LongplayNumbers.Read(pixels,width,height,wide:true),n=>n.Digits=="200" && n.Quality>=85);
    }
}
