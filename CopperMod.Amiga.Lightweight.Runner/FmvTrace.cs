using CopperMod.Amiga.Lightweight;

// Limit output to control events. Do not copy firmware, FIFO data or frames into the log.
internal sealed class FmvTrace
{
    private int _events, _accesses, _polls;
    private readonly Dictionary<uint, uint> _reads = [];

    public void Observe(LightweightCd32FmvAccess access)
    {
        if (access.Kind is "R" or "W")
        {
            if (_accesses >= 2048 || access.Port is 0x70042 or 0x70046 or 0x70088 or 0x7008C or 0x70056) return;
            if (access.Kind == "R")
            {
                if (_reads.TryGetValue(access.Port, out uint last) && last == access.Value) return;
                _reads[access.Port] = access.Value;
            }
            _accesses++;
        }
        else if (access.Kind == "IRQ" || access.Kind == "CMD" && access.Port is 0x408 or 0x8001 or 0x8312)
        {
            // Periodic acknowledgements must leave room for end-of-stream commands.
            if (_polls >= 1024) return;
            _polls++;
        }
        else
        {
            if (_events >= 32768) return;
            _events++;
        }
        Console.WriteLine($"FMV {access.Cycle} {access.Kind} {access.Port:X5} {access.Value:X4} {access.Extra:X}");
    }
}
