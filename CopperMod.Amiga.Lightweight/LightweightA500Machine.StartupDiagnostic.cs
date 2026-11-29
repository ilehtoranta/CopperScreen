using System.Buffers.Binary;

namespace CopperMod.Amiga.Lightweight;

internal enum StartupRamPattern { Default, Zero, Ones, Checkerboard, Seeded }

public sealed partial class LightweightA500Machine
{
    // Use only after the ROM reset and media setup, before any guest execution.
    internal void PrepareStartupDiagnostic(StartupRamPattern ramPattern, uint seed, int delayCycles)
    {
        ThrowIfDisposed();
        if (!_romLoaded || !_overlayEnabled || Cycle != 0)
            throw new InvalidOperationException("Startup diagnostics require a freshly reset ROM boot.");
        if (delayCycles < 0 || delayCycles >= NextFrameCycle)
            throw new ArgumentOutOfRangeException(nameof(delayCycles),
                $"Startup delay must be between 0 and {NextFrameCycle - 1} motherboard cycles for this profile.");

        if (ramPattern != StartupRamPattern.Default)
        {
            FillStartupRam(_chipRam, ramPattern, ref seed);
            FillStartupRam(_slowRam, ramPattern, ref seed);
            if (_fastRam is not null) FillStartupRam(_fastRam.Memory, ramPattern, ref seed);
            InvalidateCpuMemoryMap();
        }

        if (delayCycles != 0)
        {
            // Keep the ROM reset PC and stack. Advance actual peripheral phases before the first instruction.
            AdvanceHardwareTo(delayCycles);
            SynchronizeCpuToBoardCycle(Cycle);
        }
    }

    private static void FillStartupRam(Span<byte> ram, StartupRamPattern pattern, ref uint state)
    {
        switch (pattern)
        {
            case StartupRamPattern.Zero:
                ram.Clear();
                break;
            case StartupRamPattern.Ones:
                ram.Fill(0xFF);
                break;
            case StartupRamPattern.Checkerboard:
                for (var offset = 0; offset < ram.Length; offset += 2)
                    BinaryPrimitives.WriteUInt16BigEndian(ram[offset..], 0xAA55);
                break;
            case StartupRamPattern.Seeded:
                // Diagnostic v1 uses a fixed 32-bit counter and mixer, continuous across RAM banks.
                unchecked
                {
                    for (var offset = 0; offset < ram.Length; offset += 4)
                    {
                        state += 0x9E3779B9u;
                        var word = state;
                        word = (word ^ (word >> 16)) * 0x85EBCA6Bu;
                        word = (word ^ (word >> 13)) * 0xC2B2AE35u;
                        BinaryPrimitives.WriteUInt32BigEndian(ram[offset..], word ^ (word >> 16));
                    }
                }
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(pattern));
        }
    }
}
