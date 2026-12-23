using CopperScreen;

namespace CopperScreen.Tests;

public class ColdOutcomeOcrTests
{
    [Theory]
    [InlineData("YOU WIN",1)]
    [InlineData("YOU DIED",2)]
    [InlineData("YOU WIN",3)]
    public void ReadsWholeResultLineWithWordBoundaries(string text,int scale)
    {
        Dictionary<char,int[]> glyphs=new()
        {
            ['Y']=[17,17,10,4,4,4,4], ['O']=[14,17,17,17,17,17,14],
            ['U']=[17,17,17,17,17,17,14], ['W']=[17,17,17,21,21,27,17],
            ['I']=[31,4,4,4,4,4,31], ['N']=[17,25,25,21,19,19,17],
            ['D']=[30,17,17,17,17,17,30], ['E']=[31,16,16,30,16,16,31]
        };
        const int width=320,height=200;
        var pixels=new int[width*height];
        for(int i=0;i<text.Length;i++)
        {
            if(text[i]==' ') continue;
            for(int y=0;y<7*scale;y++)
            for(int x=0;x<5*scale;x++)
                if((glyphs[text[i]][y/scale] & (16>>(x/scale)))!=0)
                    pixels[(y+46)*width+31+6*i*scale+x]=0xffffff;
        }
        List<string> lines=[];
        LongplayWords.Changed(pixels,new int[pixels.Length],width,height,null,lines);
        Assert.Equal(text,Assert.Single(lines));
        for(int i=0;i<pixels.Length;i++)
            if(pixels[i]==0) pixels[i]=0x2080f0;
        Assert.Contains(text,LongplayWords.ResultLines(pixels,width,height));
    }
}
