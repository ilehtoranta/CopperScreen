#if LOCAL_LATENCY
using System.Diagnostics;
namespace CopperScreen;

internal static class LocalLatency
{
    private static readonly string? Path = Environment.GetEnvironmentVariable("COPPERSCREEN_LOCAL_TRACE");
    internal static bool Enabled => !string.IsNullOrEmpty(Path);
    internal static int Capacity => Environment.GetEnvironmentVariable("COPPERSCREEN_LOCAL_BUFFERS") switch
    {
        "2" => 2, "3" => 3, "4" => 4, "6" => 6, _ => 10
    };
    private static readonly (long Time, string Stage, long Frame, int Bits, int Audio)[] Events = new (long,string,long,int,int)[262144];
    private static int count;

    internal static void Mark(string stage, long frame = 0, int bits = 0, int audio = -1)
    {
        if (!Enabled) return;
        var time = Stopwatch.GetTimestamp();
        int slot = Interlocked.Increment(ref count) - 1;
        if (slot < Events.Length) Events[slot] = (time, stage, frame, bits, audio);
    }

    internal static void Field(long frame, ICopperScreenSession session, int[] pixels, int queued)
    {
        int bits = 0;
        if (session.Width is 908 or 912 && pixels.Length >= session.Width * 440)
            for (int i = 0; i < 16; i++)
                if ((pixels[(65 + 10 * i) * 2 * session.Width + session.Width / 2] & 255) > 128)
                    bits |= 1 << i;
        Mark("field", frame, bits, queued);
    }

    internal static void Save()
    {
        if (!Enabled) return;
        int length = Volatile.Read(ref count);
        using var output = new StreamWriter(new FileStream(Path!, FileMode.CreateNew));
        output.WriteLine("ns,stage,frame,bits,audio");
        if (length > Events.Length) { output.WriteLine("0,overflow,0,0,0"); return; }
        foreach (var e in Events.Take(length).OrderBy(e => e.Time))
            output.WriteLine($"{(long)(e.Time * (1e9 / Stopwatch.Frequency))},{e.Stage},{e.Frame},{e.Bits},{e.Audio}");
    }
}
#endif
