using CopperMod.Amiga.Lightweight;

// Bounded task-file observations. Never include guest file contents.
internal sealed class AtaTrace : ILightweightStorageObserver
{
    private int _lines;
    private uint _lastAddress = uint.MaxValue, _lastRead;
    public void ReadCommand(bool ide, ulong sector, uint bytes, long cycle)
    {
        if (ide && _lines++ < 4096) Console.WriteLine($"ATA {cycle} READ {sector} bytes={bytes}");
    }
    public void MediaRead(ulong sector, long cycle) { }
    public void PioRead(int bytes, long cycle) { }
    public void Completed(bool ide, long cycle) { }
    public void AtaAccess(uint address, int bytes, bool write, uint value, long cycle)
    {
        if (address < 0xda0000 || _lines >= 4096) return;
        if (bytes == 2 && (address & 0x00ffdfdc) == 0xda0000) return;
        if (!write && _lastAddress == address && _lastRead == value && address != 0xde1000) return;
        _lastAddress = write ? uint.MaxValue : address;
        _lastRead = value;
        _lines++;
        Console.WriteLine($"ATA {cycle} {(write ? 'W' : 'R')}{bytes} {address:X6} {value:X}");
    }
}
