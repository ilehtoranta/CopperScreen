using CopperDisk;

namespace CopperMod.Amiga.Lightweight;

// H6b1: ideal standard-ADF read input, not an analog Paula PLL model.
// Nominal 300/150 RPM is independent of ADKCON.FAST and of drive selection.
// All external bit arrivals are sampled on the canonical clock's next CCK.
internal partial struct LightweightDiskSerial
{
    public LightweightDiskSerial() { }

    internal const int TrackBits = AmigaDosTrackEncoder.EncodedTrackByteCount * 8;
    private LightweightDiskReceiver _receiver;
    private bool _idle;
    private int _receiveBits;
    private ushort _shift;
    private byte _data;
    private bool _byteReady;
    private bool _wordEqual;
    private byte _slowPhase;
    private int _slowFirstBit;
#if LIGHTWEIGHT_DIAGNOSTICS
    private bool _injectedInput;
#endif

    internal ushort Shift => _shift;
    internal bool IsIdle => _idle;

    internal void Reset()
    {
        _receiver.Reset();
        _idle = false;
        _receiveBits = 0;
        _shift = 0;
        _data = 0;
        _byteReady = _wordEqual = false;
        _slowPhase = 0;
        _slowFirstBit = 0;
    }

    internal void OnDriveChanged(LightweightFloppyDrive drive, long cycle, bool mediaChanged = false)
    {
        if (drive.UpdateRotation(cycle, mediaChanged) && drive.Selected)
            _slowPhase = 0;
    }

    internal void Step(long cycle, LightweightFloppyDrive drive, LightweightA500Machine machine, bool receive = true)
    {
        if (drive.Selected && receive)
        {
            var bit = drive.ReadBit();
            if (drive.UsesPreservedReceiver)
            {
                if (_receiver.Active)
                {
                    AdvanceReceiver(cycle, machine);
                    if (bit != 0) _receiver.Pulse();
                }
            }
            else
            {
                if ((machine.Adkcon & 0x0100) == 0 || _slowPhase != 0) bit = RecoverSlowCell(bit);
                if (bit >= 0) Receive(bit, cycle, machine);
            }
        }

        AdvanceDrive(cycle, drive, machine);
    }

    internal void StepSharedReadLine(long cycle, LightweightFloppyDrive[] drives, LightweightA500Machine machine)
    {
        // A selected drive can pull the shared read line low. Pulses sampled
        // in the same CCK reach Paula as one assertion of that line.
        var pulse = false;
        foreach (var drive in drives)
        {
            if (drive.NextBitCycle != cycle) continue;
            pulse |= drive.Selected && drive.ReadBit() != 0;
            AdvanceDrive(cycle, drive, machine);
        }
        if (pulse)
        {
            AdvanceReceiver(cycle, machine);
            _receiver.Pulse();
        }
    }

    private static void AdvanceDrive(long cycle, LightweightFloppyDrive drive, LightweightA500Machine machine)
    {
        if (drive.AdvanceRotation() && drive.Selected)
            machine.LatchDiskIndex(cycle);
    }

    internal void ConfigureReceiver(long cycle, bool active, bool idle, LightweightA500Machine machine)
    {
#if LIGHTWEIGHT_DIAGNOSTICS
        if (_injectedInput && idle) active = idle = false;
#endif
        if (_idle && !idle) AdvanceIdle(cycle, machine);
        _idle = idle;
        var fast = (machine.Adkcon & 0x0100) != 0;
        if (active) { _receiver.Enable(cycle, fast); _receiver.SetFast(fast); }
        else if (_receiver.Active) _receiver.Reset();
    }

    internal long NextRecoveredCycle(LightweightA500Machine machine)
    {
        if (!_receiver.Active) return long.MaxValue;
        if (!_idle || _receiver.PendingPulse) return _receiver.NextCycle;
        if ((_receiveBits & 7) == 0 && (machine.Adkcon & 0x0200) != 0) return long.MaxValue;

        // Keep real serial events while the input can change sync or feed a
        // transfer. Steady zero input otherwise needs only its projected state.
        return machine.DiskDmaActive || _shift != 0 ||
            (!_wordEqual && machine.GetCustomRegister(LightweightRegisters.Dsksync) == 0)
            ? _receiver.NextCycle : long.MaxValue;
    }

    internal void AdvanceIdle(long cycle, LightweightA500Machine machine)
    {
        if (!_idle || _receiver.NextCycle > cycle || NextRecoveredCycle(machine) != long.MaxValue) return;
        var cells = _receiver.AdvanceEmpty(cycle & ~1L);
        if (cells == 0) return;
        if ((machine.Adkcon & 0x0200) != 0)
        {
            var phase = _receiveBits & 7;
            cells = phase == 0 ? 0 : Math.Min(cells, 8 - phase);
        }
        if (cells == 0) return;

        var byteBoundary = 8 - (_receiveBits & 7);
        var wordSync = _wordEqual && (machine.Adkcon & 0x0400) != 0;
        if (cells >= byteBoundary && (!wordSync || byteBoundary == 1))
        {
            _data = 0;
            _byteReady = true;
        }
        _receiveBits = wordSync ? 0 : (_receiveBits + (int)(cells & 15)) & 15;
    }

    internal void AdvanceReceiver(long cycle, LightweightA500Machine machine)
    {
        if (!_receiver.Active) return;
        var bit = _receiver.Advance(cycle);
        _receiver.SetFast((machine.Adkcon & 0x0100) != 0);
        if (bit >= 0) Receive(bit, cycle, machine);
    }

    private void Receive(int bit, long cycle, LightweightA500Machine machine)
    {
        if ((_receiveBits & 7) == 0 && bit == 0 && (machine.Adkcon & 0x0200) != 0) return;
        _shift = (ushort)((_shift << 1) | bit);
        _receiveBits = (_receiveBits + 1) & 15;
        if ((_receiveBits & 7) == 0)
        {
            _data = (byte)_shift;
            _byteReady = true;
        }
        CompareSync(cycle, machine);
        PublishReceivedBit(_shift, _wordEqual, cycle, machine);
    }

    private void PublishReceivedBit(ushort shift, bool equal, long cycle, LightweightA500Machine machine)
    {
        var wordComplete = _receiveBits == 0;
        // The serial phase runs before DSKLEN is armed. A live WORDSYNC
        // match realigns the following bits, regardless of the DMA gate.
        if (equal && (machine.Adkcon & 0x0400) != 0) _receiveBits = 0;
        if (machine.DiskDmaActive) machine.ReceiveDiskTransferBit(shift, equal, wordComplete, cycle);
    }

#if LIGHTWEIGHT_DIAGNOSTICS
    // Externally supplied test samples own the input line.
    internal void UseInjectedInput() => _injectedInput = true;

    internal void InjectReceivedBit(ushort shift, bool equal, long cycle, LightweightA500Machine machine)
    {
        _receiveBits = (_receiveBits + 1) & 15;
        PublishReceivedBit(shift, equal, cycle, machine);
    }
#endif

    internal void CompareSync(long cycle, LightweightA500Machine machine)
    {
        var equal = _shift == machine.GetCustomRegister(LightweightRegisters.Dsksync);
        if (equal && !_wordEqual)
            machine.LatchDiskSync(cycle);
        _wordEqual = equal;
    }

    // Bounded ideal-ADF model, not a Paula PLL implementation (LWA-DISK-010).
    // WinUAE's 2us-to-4us grouping uses two source cells, or three if the
    // second contains a pulse. Consume them causally, without looking ahead
    // or changing rotation. Publish at completion; an accepted window survives
    // FAST writes. That transition phase still requires hardware verification.
    private int RecoverSlowCell(int bit)
    {
        if (_slowPhase == 0)
        {
            _slowFirstBit = bit;
            _slowPhase = 1;
            return -1;
        }
        if (_slowPhase == 1 && bit != 0)
        {
            _slowPhase = 2;
            return -1;
        }
        var recovered = _slowPhase == 2 ? 1 : _slowFirstBit;
        _slowPhase = 0;
        return recovered;
    }

    internal ushort ReadByteStatus(LightweightRegisters registers, bool dmaActive)
    {
        var length = registers.Read(LightweightRegisters.Dsklen);
        var value = (ushort)(_data | (_byteReady ? 0x8000 : 0) |
            (_wordEqual ? 0x1000 : 0) | ((length & 0x4000) >> 1) |
            // DMAEN is the armed transfer latch, not the last DSKLEN write.
            (dmaActive && (registers.Dmacon & 0x0210) == 0x0210 ? 0x4000 : 0));
        _byteReady = false;
        return value;
    }

}
