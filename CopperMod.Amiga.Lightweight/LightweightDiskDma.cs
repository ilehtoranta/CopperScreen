namespace CopperMod.Amiga.Lightweight;

// Disk serial words queue in Paula, then Agnus accepts a RAM address
// before the following output phase transfers the word.
internal partial struct LightweightDiskDma
{
    public LightweightDiskDma() { }

    private ulong _fifo;
    private int _fifoCount;
    private bool _armed;
    private bool _waitingForSync;
    private bool _pendingCounts;
    private long _inputCycle = long.MaxValue;
    private bool _readSamplePending;
    private int _readGrants;
    private uint _pendingAddress;
    private ushort _pendingData;
    private bool _pendingWrite;
    private ushort _writeShift;
    private int _writeShiftBits, _writeBitsRemaining;
    private long _writeCycle = long.MaxValue;
    private bool _beamHeld;
    private long _beamOffset;

    internal bool Active { get; private set; }
    internal bool Writing { get; private set; }
    internal int Remaining { get; private set; }
    internal long NextCycle { get; private set; } = long.MaxValue;
    internal long PendingOutputCycle { get; private set; } = long.MaxValue;
    internal long LastOutputCycle { get; private set; } = long.MinValue;

    internal void Reset()
    {
        _beamHeld = false;
        _beamOffset = 0;
        _fifo = 0;
        _fifoCount = Remaining = 0;
        _armed = _waitingForSync = _pendingCounts = Active = false;
        _pendingAddress = 0;
        _pendingData = 0;
        Writing = _pendingWrite = false;
        _writeShift = 0;
        _writeShiftBits = _writeBitsRemaining = 0;
        _writeCycle = long.MaxValue;
        ClearInputSchedule();
        PendingOutputCycle = NextCycle = long.MaxValue;
        LastOutputCycle = long.MinValue;
    }

    internal void WriteLength(ushort value, long cycle, LightweightA500Machine machine)
    {
        var previouslyArmed = _armed;
        _armed = (value & 0x8000) != 0;
        if (!_armed)
        {
            Cancel();
            return;
        }
        if (!previouslyArmed) return;
        if (Active)
        {
            machine.ReportUnsupportedFeature("active DSKLEN reprogramming without cancellation");
            return;
        }

        Cancel(); // Does not revoke a preceding transfer's accepted RAM word.
        Remaining = value & 0x3FFF;
        _waitingForSync = (value & 0x4000) == 0 && (machine.Adkcon & 0x0400) != 0;
        if (Remaining == 0 && !_waitingForSync)
        {
            _armed = false;
            machine.LatchDiskBlock(cycle);
            return;
        }
        Active = true;
        Writing = (value & 0x4000) != 0;
        if (Writing)
        {
            // HRM: the last three transmitted bits are lost. Software pads
            // writes with a spare word. Completion belongs to the serializer.
            _writeBitsRemaining = Remaining * 16 - 3;
            if (DmaEnabled(machine)) ScheduleInput(cycle, machine);
            RefreshNextCycle();
        }
    }

    private void Cancel()
    {
        Active = Writing = _waitingForSync = _pendingCounts = false;
        Remaining = _fifoCount = 0;
        _fifo = 0;
        ClearInputSchedule();
        _writeCycle = long.MaxValue;
        _writeShiftBits = _writeBitsRemaining = 0;
        NextCycle = PendingOutputCycle;
    }

    internal void OnDmaconChanged(long cycle, LightweightA500Machine machine)
    {
        if (!DmaEnabled(machine))
        {
            ClearInputSchedule();
            _writeCycle = long.MaxValue;
        }
        else
        {
            ScheduleInput(cycle, machine);
            ScheduleWrite(cycle, machine);
        }
        RefreshNextCycle();
    }

    internal void ReceiveBit(
        ushort shift, bool wordEqual, bool wordComplete, long cycle, LightweightA500Machine machine)
    {
        System.Diagnostics.Debug.Assert(Active);
        if (Writing) return;
        if (_waitingForSync)
        {
            // DSKLEN latches the initial gate; clearing WORDSYNC does not
            // release it. The receiver keeps assembling words while we wait.
            if (wordEqual && DmaEnabled(machine))
            {
                _waitingForSync = false;
                // The matching input is not transferred, even if it coincides
                // with a word boundary while live alignment is disabled.
                // Even a zero-length synchronized read must pass the start
                // gate. It completes here without requesting a RAM word.
                if (Remaining == 0)
                {
                    Active = _armed = false;
                    machine.LatchDiskBlock(cycle);
                }
            }
            return;
        }

        if (wordComplete)
        {
            if (DmaEnabled(machine) && Remaining > _fifoCount + (_pendingCounts ? 1 : 0))
            {
                if (Remaining == 1)
                {
                    // No earlier word is buffered or in flight. Paula sees
                    // the empty FIFO at the end of the serial countdown,
                    // before it can queue this final word for RAM.
                    Remaining = 0;
                    machine.SetDiskLengthFromDma(0);
                    CompleteRead(cycle, machine);
                    RefreshNextCycle();
                }
                else if (_fifoCount == 3)
                {
                    // After DMA resumes, the idle receiver can finish another
                    // zero word before the next request sample. A full FIFO
                    // rejects it without consuming length or changing grants.
                    // Overruns carrying media data still need hardware evidence.
                    if (shift != 0 || !machine.DiskReadLineIdle)
                        machine.ReportUnsupportedFeature("disk FIFO overrun timing");
                }
                else
                {
                    _fifo |= (ulong)shift << (_fifoCount * 16);
                    _fifoCount++;
                    ScheduleInput(cycle, machine, beforeReadSample: true);
                    RefreshNextCycle();
                }
            }
        }
    }

    internal void Step(long cycle, LightweightA500Machine machine)
    {
        System.Diagnostics.Debug.Assert(cycle == NextCycle);
        if (cycle == PendingOutputCycle)
        {
            if (_pendingWrite)
            {
                var data = machine.ReadChipWordBus(_pendingAddress);
                if (_pendingCounts)
                {
                    _fifo |= (ulong)data << (_fifoCount * 16);
                    _fifoCount++;
                    ScheduleWrite(cycle, machine);
                }
            }
            else
            {
                machine.WriteChipWordBus(_pendingAddress, _pendingData);
                machine.SetDiskDataFromDma(_pendingData);
            }
            PendingOutputCycle = long.MaxValue;
            LastOutputCycle = cycle; // Also excludes a CPU arriving at this CCK.
            if (_pendingCounts)
            {
                _pendingCounts = false;
                Remaining--;
                // At OCS OUTC, Paula can complete with one word still in the
                // FIFO. That word missed the line's request sample.
                if (!_pendingWrite && Remaining == 1 && _fifoCount == 1 &&
                    !machine.IsEcsAgnus &&
                    cycle == machine.LineStartCycle + 12 * LightweightClock.CpuCyclesPerColorClock)
                {
                    Remaining = 0;
                }
                machine.SetDiskLengthFromDma(Remaining);
                if (Remaining == 0 && !_pendingWrite) CompleteRead(cycle, machine);
                if (Writing && DmaEnabled(machine)) ScheduleInput(cycle, machine);
            }
        }
        if (cycle == _inputCycle)
        {
            _inputCycle = long.MaxValue;
            if (_readSamplePending)
            {
                _readSamplePending = false;
                _readGrants = _fifoCount;
                _inputCycle = cycle + 24 - 4 * _readGrants;
            }
            else if (Active && DmaEnabled(machine) &&
                (Writing ? Remaining > 0 && _fifoCount < 3 : _fifoCount != 0))
            {
                _pendingAddress = machine.GetDiskPointer();
                _pendingWrite = Writing;
                if (!Writing)
                {
                    _pendingData = (ushort)_fifo;
                    _fifo >>= 16;
                    _fifoCount--;
                }
                _pendingCounts = true;
                PendingOutputCycle = cycle + LightweightClock.CpuCyclesPerColorClock;
                // Agnus accepts an address and increments its pointer here.
                // Later register writes cannot retarget this accepted word.
                machine.SetDiskPointerFromDma(_pendingAddress + 2);
                if (!Writing)
                {
                    if (_readGrants > 1)
                    {
                        _readGrants--;
                        _inputCycle = cycle + 4;
                    }
                    else
                    {
                        _readGrants = 0;
                        ScheduleInput(cycle, machine);
                    }
                }
            }
        }
        if (cycle == _writeCycle) StepWrite(cycle, machine);
        RefreshNextCycle();
    }

    private void CompleteRead(long cycle, LightweightA500Machine machine)
    {
        Active = _armed = false;
        _fifo = 0;
        _fifoCount = 0;
        ClearInputSchedule();
        machine.LatchDiskBlock(cycle);
    }

    private static bool DmaEnabled(LightweightA500Machine machine)
        => (machine.Dmacon & 0x0210) == 0x0210;

    internal void OnBeamSyncChanged(long cycle, LightweightA500Machine machine)
    {
        _beamHeld = !machine.BeamSyncRunning;
        _beamOffset = machine.BeamCycleOffset;
        ClearInputSchedule();
        if (!_beamHeld && DmaEnabled(machine)) ScheduleInput(cycle, machine);
        RefreshNextCycle();
    }

    private void ScheduleInput(long cycle, LightweightA500Machine machine, bool beforeReadSample = false)
    {
        if (_beamHeld || !Active || _inputCycle != long.MaxValue ||
            (Writing ? Remaining == 0 || _fifoCount + (_pendingCounts ? 1 : 0) >= 3 : _fifoCount == 0)) return;
        if (!machine.IsEcsAgnus)
        {
            if (Writing)
            {
                _inputCycle = NextInputAfter(cycle - _beamOffset) + _beamOffset;
                return;
            }

            // Sample the OCS disk request with the other Paula requests at H1.
            // Paula fills the last stages first, so a lone word requests H11.
            var lineStart = cycle - (cycle - _beamOffset) % LightweightClock.CpuCyclesPerLine;
            var sample = lineStart + LightweightClock.CpuCyclesPerColorClock;
            var passedSample = cycle > sample || cycle == sample && !beforeReadSample;
            _inputCycle = passedSample ? sample + LightweightClock.CpuCyclesPerLine : sample;
            _readSamplePending = true;
            return;
        }
        var line = machine.LineStartCycle;
        _inputCycle = line + 14 > cycle ? line + 14 : line + 18 > cycle ? line + 18 :
            line + 22 > cycle ? line + 22 : line + machine.LineCycles + 14;
    }

    private void ScheduleWrite(long cycle, LightweightA500Machine machine)
    {
        if (Writing && DmaEnabled(machine) && _writeCycle == long.MaxValue &&
            (_writeShiftBits != 0 || _fifoCount != 0))
            _writeCycle = cycle + ((machine.Adkcon & 0x0100) != 0 ? 14 : 28);
    }

    private void StepWrite(long cycle, LightweightA500Machine machine)
    {
        _writeCycle = long.MaxValue;
        if (_writeShiftBits == 0)
        {
            _writeShift = (ushort)_fifo;
            _writeShiftBits = 16;
            _fifo >>= 16;
            _fifoCount--;
            ScheduleInput(cycle, machine);
        }
        machine.WriteDiskBit(_writeShift >> 15, cycle, (machine.Adkcon & 0x0100) == 0);
        _writeShift <<= 1;
        _writeShiftBits--;
        if (--_writeBitsRemaining == 0)
        {
            Active = Writing = _armed = false;
            _writeShiftBits = _fifoCount = 0;
            _fifo = 0;
            _inputCycle = long.MaxValue;
            machine.LatchDiskBlock(cycle);
        }
        else ScheduleWrite(cycle, machine);
    }

    // Accepted input is one CCK before each physical OUT8/OUTA/OUTC. A
    // newly available word cannot retroactively occupy the current input.
    internal static long NextInputAfter(long cycle)
    {
        var line = cycle - cycle % LightweightClock.CpuCyclesPerLine;
        if (line + 14 > cycle) return line + 14;
        if (line + 18 > cycle) return line + 18;
        if (line + 22 > cycle) return line + 22;
        return line + LightweightClock.CpuCyclesPerLine + 14;
    }

    private void ClearInputSchedule()
    {
        _inputCycle = long.MaxValue;
        _readSamplePending = false;
        _readGrants = 0;
    }

    private void RefreshNextCycle() => NextCycle = Math.Min(_writeCycle, Math.Min(_inputCycle, PendingOutputCycle));
}
