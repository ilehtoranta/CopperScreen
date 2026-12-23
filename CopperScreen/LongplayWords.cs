namespace CopperScreen;

// Uppercase bitmap OCR. Recognize shapes without a vocabulary or fixed screen regions.
internal static class LongplayWords
{
    private static readonly int[][] Font =
    [
        [14,17,17,31,17,17,17],[30,17,17,30,17,17,30],[14,17,16,16,16,17,14],
        [30,17,17,17,17,17,30],[31,16,16,30,16,16,31],[31,16,16,30,16,16,16],
        [14,17,16,23,17,17,15],[17,17,17,31,17,17,17],[31,4,4,4,4,4,31],
        [7,2,2,2,2,18,12],[17,18,20,24,20,18,17],[16,16,16,16,16,16,31],
        [17,27,21,21,17,17,17],[17,25,25,21,19,19,17],[14,17,17,17,17,17,14],
        [30,17,17,30,16,16,16],[14,17,17,17,21,18,13],[30,17,17,30,20,18,17],
        [15,16,16,14,1,1,30],[31,4,4,4,4,4,4],[17,17,17,17,17,17,14],
        [17,17,17,17,17,10,4],[17,17,17,21,21,27,17],[17,17,10,4,10,17,17],
        [17,17,10,4,4,4,4],[31,1,2,4,8,16,31]
    ];

    private static (char Letter,int Error) Match(bool[] ink,int stride,int x,int y,int w,int h)
    {
        if (w*4 <= h) return ('I',4);
        Span<int> cells = stackalloc int[35];
        for (int row=0; row<7; row++)
        for (int col=0; col<5; col++)
        {
            int on=0, total=0;
            for (int j=row*h/7;j<(row+1)*h/7;j++)
            for (int i=col*w/5;i<(col+1)*w/5;i++)
            {
                if (ink[(y+j)*stride+x+i]) on++;
                total++;
            }
            cells[row*5+col] = total == 0 ? 0 : on*100/total;
        }
        int best=int.MaxValue, next=int.MaxValue, index=0;
        for (int k=0;k<Font.Length;k++)
        {
            int score=0;
            for (int i=0;i<35;i++)
            {
                int v=cells[i];
                score += (Font[k][i/5] & (16 >> (i%5))) != 0 ? 100-v : v;
            }
            if (score < best) { next=best; best=score; index=k; }
            else next=Math.Min(next,score);
        }
        // Distinguish diagonal joins and a low crossbar in heavy fonts.
        if (index=='N'-'A' && cells[4]>=40 && cells[34]>=40 && cells[19]<30 && cells[17]>=50)
            index='K'-'A';
        if (index=='N'-'A' && cells[0]<50 && cells[4]<50 && cells[2]>=50 &&
            cells[22]>=50 && cells[32]<50) index='A'-'A';
        return ((char)('A'+index),best/35 + Math.Max(0,100-(next-best))/15);
    }

    internal readonly record struct Bounds(int Left,int Top,int Right,int Bottom)
    {
        internal bool Contains(int x,int y) => x>=Left && x<=Right && y>=Top && y<=Bottom;
    }

    // Isolate monochrome bitmap glyphs even when other bright objects share their rows.
    internal static string[] ResultLines(int[] pixels,int width,int height)
    {
        List<string> lines=[];
        Changed(pixels,new int[pixels.Length],width,height,null,lines);
        var visited=new bool[pixels.Length];
        var pending=new int[pixels.Length];
        var glyphs=new List<(int Color,int Bottom,int Height,int X,int Right,char Letter,int Error)>();
        var ink=new bool[48*48];
        for(int i=0;i<pixels.Length;i++)
        {
            if(visited[i]) continue;
            int color=pixels[i],left=i%width,right=left,top=i/width,bottom=top,count=1;
            pending[0]=i;
            visited[i]=true;
            for(int j=0;j<count;j++)
            {
                int x=pending[j]%width,y=pending[j]/width;
                left=Math.Min(left,x); right=Math.Max(right,x); bottom=Math.Max(bottom,y);
                for(int yy=Math.Max(0,y-1);yy<=Math.Min(height-1,y+1);yy++)
                for(int xx=Math.Max(0,x-1);xx<=Math.Min(width-1,x+1);xx++)
                {
                    int at=yy*width+xx;
                    if(visited[at] || pixels[at]!=color) continue;
                    visited[at]=true;
                    pending[count++]=at;
                }
            }
            int w=right-left+1,h=bottom-top+1;
            if(h is <7 or >48 || w>h || w<5 && w*4>h || count<h) continue;
            Array.Clear(ink);
            for(int j=0;j<count;j++) ink[(pending[j]/width-top)*48+pending[j]%width-left]=true;
            var (letter,error)=Match(ink,48,0,0,w,h);
            // Thick vertical stems make H and N nearly identical after grid resampling.
            // The centre of H is mirror symmetric. A diagonal shifts across the gap.
            if(letter is 'H' or 'N' && w>=7)
            {
                int asymmetry=0;
                for(int y=0;y<h;y++)
                for(int x=w/3;x<w/2;x++)
                    if(ink[y*48+x]!=ink[y*48+w-1-x]) asymmetry++;
                letter=asymmetry>=2 ? 'N' : 'H';
            }
            glyphs.Add((color,bottom,h,left,right,letter,error));
        }
        foreach(var row in glyphs.GroupBy(g=>(g.Color,g.Bottom,g.Height)).Where(g=>g.Count() is >=3 and <=40))
        {
            string line="";
            int edge=-1,error=0;
            foreach(var g in row.OrderBy(g=>g.X))
            {
                if(edge>=0 && g.X-edge>g.Height/2) line+=" ";
                line+=g.Letter;
                edge=g.Right+1;
                error+=g.Error;
            }
            if(error<=33*row.Count()) lines.Add(line);
        }
        return lines.Distinct().ToArray();
    }

    internal static string[] Changed(int[] pixels,int[] baseline,int width,int height,List<Bounds>? boxes=null,
        List<string>? lines=null)
    {
        if (pixels.Length != checked(width*height) || baseline.Length != pixels.Length)
            throw new ArgumentException("Expected matched pictures.");
        static int Value(int c) => Math.Max((c>>16)&255,Math.Max((c>>8)&255,c&255));
        var ink = new bool[pixels.Length];
        var changes = new int[height];
        var columns = new int[width];
        var readings = new List<(string Text,int Error)>();
        const int threshold = 128;
        for (int i=0;i<ink.Length;i++)
        {
            ink[i]=Value(pixels[i]) >= 80;
            if (Value(pixels[i]) >= threshold && Value(baseline[i]) < threshold) changes[i/width]++;
        }
        int minimum=Math.Max(3,changes.Max()/4);
        for (int top=0;top<height;top++)
        {
            if (changes[top]<minimum) continue;
            int bottom=top;
            while (bottom+1<height && changes[bottom+1]>=minimum) bottom++;
            if (bottom+1<height && changes[bottom+1]>=minimum/2 && changes[bottom+1]>0) bottom++;
            int h=bottom-top+1, y=top;
            top=bottom;
            if (h is < 7 or > 48) continue;
            Array.Clear(columns);
            for (int j=y;j<=bottom;j++)
            for (int i=0;i<width;i++)
                if (Value(pixels[j*width+i])>=threshold) columns[i]++;
            int edge=0, error=0, changed=0, start=0, last=0;
            string word="";
            List<string>? row=lines==null ? null : [];
            bool incomplete=false;
            void Flush()
            {
                if (word.Length is >= 3 and <= 16 && changed >= word.Length*h &&
                    error <= word.Length*33 && readings.Count < 64)
                {
                    readings.Add((word,error/word.Length));
                    row?.Add(word);
                    boxes?.Add(new(start-2,y-2,last+2,bottom+2));
                }
                else if(word.Length>0) incomplete=true;
                word=""; error=changed=0;
            }
            for (int x=0;x<width;x++)
            {
                if (columns[x]==0) continue;
                int left=x;
                while (x+1<width && columns[x+1]>0) x++;
                int w=x-left+1;
                if (left-edge>h/2) Flush();
                edge=x+1;
                if (w>h || w<Math.Max(1,h/8) || w<5 && w*4>h) { incomplete=true; Flush(); continue; }
                var glyph=Match(ink,width,left,y,w,h);
                if (glyph.Error>52) { incomplete=true; Flush(); continue; }
                if(word.Length==0) start=left;
                last=x;
                word+=glyph.Letter;
                error+=glyph.Error;
                for (int j=y;j<=bottom;j++)
                for (int i=left;i<=x;i++)
                    if (ink[j*width+i] && Value(baseline[j*width+i])<80) changed++;
            }
            Flush();
            if(!incomplete && row is { Count:>0 }) lines!.Add(string.Join(" ",row));
        }
        return readings.GroupBy(r => r.Text).OrderByDescending(g => g.Count())
            .ThenByDescending(g => g.Key.Length).ThenBy(g => g.Min(r => r.Error))
            .Select(g => g.Key).Take(3).ToArray();
    }
}
