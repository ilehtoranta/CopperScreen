using System.Runtime.CompilerServices;

namespace CopperMod.Amiga.Lightweight;

/// <summary>
/// Compact Agnus/Alice sprite DMA sequencer. Each fixed sprite slot has an
/// address-input CCK and a following Chip-RAM output CCK. Accepted addresses
/// remain physical transactions even if control or pointers change meanwhile.
/// </summary>
internal sealed partial class LightweightSpriteDma
{
    private enum WordPurpose : byte
    {
        ControlPos,
        ControlCtl,
        DataA,
        DataB
    }

    private const int ChannelCount = 8;
    private const int PalControlReloadLine = 25;
    private const ushort DmaconMaster = 0x0200;
    private const ushort DmaconSprite = 0x0020;
    // HRM figure 6-9 places sprite 0 at $15/$17 through sprite 7 at
    // $31/$33. As with bitplanes, this owner's RAM output follows its
    // address-input CCK. Sprite 6 must finish before a $30 bitplane run.
    private const int FirstOutputHorizontal = 0x16;
    private const int LastOutputHorizontal = 0x34;
    private const int FirstInputHorizontal = FirstOutputHorizontal - 1;
    private const int LastInputHorizontal = LastOutputHorizontal - 1;
    private const long FirstFieldInputOffset =
        PalControlReloadLine * LightweightClock.CpuCyclesPerLine +
        FirstInputHorizontal * LightweightClock.CpuCyclesPerColorClock;
    private readonly uint _addressMask;
    private readonly int _verticalStartExtensionBit;
    private readonly int _verticalStopExtensionBit;
    private readonly int _verticalControlMask;

    internal LightweightSpriteDma(uint addressMask, bool extendedVerticalPosition)
    {
        _addressMask = addressMask;
        // ECS Agnus and Alice decode SV9/EV9 in SPRxCTL; OCS ignores them.
        _verticalStartExtensionBit = extendedVerticalPosition ? 0x0040 : 0;
        _verticalStopExtensionBit = extendedVerticalPosition ? 0x0020 : 0;
        _verticalControlMask = 0xFF06 | _verticalStartExtensionBit | _verticalStopExtensionBit;
    }

    private readonly uint[] _pointers = new uint[ChannelCount];
    private readonly ChannelState[] _channels = new ChannelState[ChannelCount];
    private long _nextInputCycle;
    private long _firstFieldInputCycle;
    private long _enableOverlapInputCycle;
    private long _unallocatedOutputCycle;
    private int _unallocatedChannel;
    private bool _hasPendingOutput;
    private int _pendingChannel;
    private WordPurpose _pendingPurpose;
    private uint _pendingAddress;
    private int _pendingFetchMode;
    private int _fetchMode, _nextFetchMode;
    private bool _scanDouble, _nextScanDouble;
    private long _fetchModeCycle = long.MaxValue;
    private long _pendingOutputCycle;
    private bool _beamHeld;
    private long _beamOffset;

    internal long NextCycle { get; private set; } = long.MaxValue;
    internal long PendingOutputCycle => _hasPendingOutput
        ? _pendingOutputCycle
        : long.MaxValue;
    internal uint PendingAddress => _hasPendingOutput ? _pendingAddress : 0;
    internal long LastInputCycle { get; private set; } = long.MinValue;
    internal long LastOutputCycle { get; private set; } = long.MinValue;
    internal int LastChannel { get; private set; } = -1;
    internal int LastWord { get; private set; } = -1;
    internal uint LastAddress { get; private set; }

    internal void Reset(long frameStartCycle)
    {
        _beamHeld = false;
        _beamOffset = frameStartCycle % LightweightClock.CpuCyclesPerLine;
        Array.Clear(_pointers);
        Array.Clear(_channels);
        _nextInputCycle = long.MaxValue;
        _firstFieldInputCycle = frameStartCycle + FirstFieldInputOffset;
        _enableOverlapInputCycle = long.MinValue;
        _unallocatedOutputCycle = long.MinValue;
        _hasPendingOutput = false;
        _pendingChannel = -1;
        _pendingPurpose = default;
        _pendingAddress = 0;
        _fetchMode = _nextFetchMode = _pendingFetchMode = 0;
        _scanDouble = _nextScanDouble = false;
        _fetchModeCycle = long.MaxValue;
        _pendingOutputCycle = long.MaxValue;
        NextCycle = long.MaxValue;
        LastInputCycle = long.MinValue;
        LastOutputCycle = long.MinValue;
        LastChannel = -1;
        LastWord = -1;
        LastAddress = 0;
    }

    internal void OnDmaconChanged(
        ushort previous,
        ushort current,
        long cycle, LightweightA500Machine machine)
    {
        var wasEnabled = IsDmaEnabled(previous);
        var enabled = IsDmaEnabled(current);
        if (wasEnabled == enabled)
        {
            return;
        }
        if (enabled)
        {
            // The sprite decision precedes the DMA enable used for bus allocation.
            _enableOverlapInputCycle = cycle + 2 * LightweightClock.CpuCyclesPerColorClock;
        }
        RescheduleAfterWrite(cycle, machine, enabled);
    }

    internal void OnRegisterWrite(
        ushort offset,
        long cycle,
        LightweightA500Machine machine)
    {
        if (machine.IsAga && offset == LightweightRegisters.Fmode)
        {
            _nextFetchMode = machine.GetCustomRegister(offset) >> 2 & 3;
            _nextScanDouble = (machine.GetCustomRegister(offset) & 0x8000) != 0;
            _fetchModeCycle = LightweightBusArbiter.AlignToSlot(cycle + 2);
            PublishNextCycle();
            return;
        }
        var enabled = IsDmaEnabled(machine.Dmacon);
        if (offset >= LightweightRegisters.SpritePosFirst &&
            offset <= LightweightRegisters.SpriteRegisterLast && (offset & 7) <= 2)
        {
            ref var state = ref _channels[(offset - LightweightRegisters.SpritePosFirst) >> 3];
            WriteControlWord(ref state, (offset & 2) == 0, machine.GetCustomRegister(offset), machine);
        }
        else if (offset >= LightweightRegisters.SpritePointerFirst &&
            offset <= LightweightRegisters.SpritePointerLast)
        {
            var channel = (offset - LightweightRegisters.SpritePointerFirst) >> 2;
            _pointers[channel] = machine.GetSpritePointer(channel);
            if (!enabled) return;
        }
        else
        {
            return;
        }
        RescheduleAfterWrite(cycle, machine, enabled);
    }

    internal void OnFrameStart(long cycle, LightweightA500Machine machine)
    {
        _firstFieldInputCycle = cycle + machine.SpriteControlReloadLine * (long)machine.LineCycles + FirstInputHorizontal * 2;
        // Prepare the next field's control reload. No sprite address input is
        // eligible before the selected vertical-blank reset line; pointers remain
        // available for CPU/Copper rewrites throughout early vertical blank.
        for (var channel = 0; channel < ChannelCount; channel++)
        {
            ref var state = ref _channels[channel];
            state.Active = false;
            state.ControlPairRaster = 0;
        }

        // Start directly at the first legal input, not at the prohibited blank
        // slots. Enable/pointer writes preserve this lower bound. Ordinary
        // slot advancement therefore needs no per-input blanking check.
        _nextInputCycle = IsDmaEnabled(machine.Dmacon) || HasVerticalControls()
            ? _firstFieldInputCycle
            : long.MaxValue;
        PublishNextCycle();
    }

    internal void Step<TPath>(long cycle, LightweightA500Machine machine)
        where TPath : struct, ILightweightExecutionPath
    {
        System.Diagnostics.Debug.Assert(
            cycle == NextCycle,
            "Sprite DMA must advance at its published physical phase.");

        if (TPath.Aga && _fetchModeCycle <= cycle)
        { _fetchMode = _nextFetchMode; _scanDouble = _nextScanDouble; _fetchModeCycle = long.MaxValue; }

        if (_hasPendingOutput && _pendingOutputCycle == cycle)
        {
            CompleteOutput<TPath>(cycle, machine);
        }

        if (_nextInputCycle == cycle)
        {
            _nextInputCycle = long.MaxValue;
            if (IsDmaEnabled(machine.Dmacon))
            {
                TryAcceptInput<TPath>(cycle, machine);
                ScheduleInputAfter<TPath>(cycle, machine);
            }
            else
            {
                CompareWithDmaDisabled(machine);
                ScheduleInputAfter<TPath>(cycle, machine, firstWordOnly: true);
            }
        }

        PublishNextCycle();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool OwnsPendingOutputSlot(long cycle)
        => _hasPendingOutput && _pendingOutputCycle == cycle;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool OwnsOutputSlot(long cycle)
        => _hasPendingOutput && _pendingOutputCycle == cycle ||
            LastOutputCycle == cycle;

    internal bool HasUnallocatedSelection(long cycle) => cycle == _unallocatedOutputCycle;

    internal void ResolveAreaBlitterCollision(long cycle, short modulo, bool descending)
    {
        if (HasUnallocatedSelection(cycle))
        {
            // The area blitter retains its own address and drives its modulo
            // onto the selected sprite pointer without a sprite transfer.
            var evenModulo = modulo & ~1;
            _pointers[_unallocatedChannel] = MaskAddress(unchecked((uint)(descending ? -evenModulo : evenModulo)));
        }
    }

    internal uint GetPointer(int channel)
        => (uint)channel < ChannelCount ? _pointers[channel] : 0;

    internal ushort GetPos(int channel)
        => (uint)channel < ChannelCount ? _channels[channel].Pos : (ushort)0;

    internal ushort GetCtl(int channel)
        => (uint)channel < ChannelCount ? _channels[channel].Ctl : (ushort)0;

    internal ushort GetDataA(int channel)
        => (uint)channel < ChannelCount ? _channels[channel].DataA : (ushort)0;

    internal ushort GetDataB(int channel)
        => (uint)channel < ChannelCount ? _channels[channel].DataB : (ushort)0;

    internal bool IsActive(int channel)
        => (uint)channel < ChannelCount && _channels[channel].Active;

    private void TryAcceptInput<TPath>(long cycle, LightweightA500Machine machine)
        where TPath : struct, ILightweightExecutionPath
    {
        var outputHorizontal = machine.BeamColorClock + 1;
        var relative = outputHorizontal - FirstOutputHorizontal;
        if ((uint)relative > LastOutputHorizontal - FirstOutputHorizontal ||
            (relative & 1) != 0)
        {
            return;
        }

        var channel = relative >> 2;
        var word = (relative >> 1) & 1;
        ref var state = ref _channels[channel];
        var line = machine.BeamLine;
        var fieldReload = line == machine.SpriteControlReloadLine;
        var control = word == 0
            ? SampleSlotComparators(ref state, line, fieldReload)
            : fieldReload || state.ControlPairRaster == line;
        if (!control && !state.Active)
        {
            return;
        }

        var purpose = control
            ? word == 0 ? WordPurpose.ControlPos : WordPurpose.ControlCtl
            : word == 0 ? WordPurpose.DataA : WordPurpose.DataB;

        // SH10 becomes the per-channel scan-double enable. Only active data
        // slots are suppressed; POS/CTL reloads at the stop still run normally.
        // Lisa retains the full previous payload for the alternate raster row.
        if (TPath.Aga && _scanDouble && (purpose is WordPurpose.DataA or WordPurpose.DataB) &&
            (state.Pos & 0x80) != 0 && ((line ^ GetVerticalStart(in state)) & 1) != 0) return;

        var outputCycle = cycle + LightweightClock.CpuCyclesPerColorClock;
        if (!machine.CanSpriteOwnOutputSlot(outputCycle))
        {
            return;
        }

        if (cycle == _enableOverlapInputCycle)
        {
            // Keep the register selection available to a blitter conflict, but
            // leave the Chip RAM slot available to other bus owners.
            _unallocatedOutputCycle = outputCycle;
            _unallocatedChannel = channel;
            return;
        }

        _hasPendingOutput = true;
        _pendingChannel = channel;
        _pendingPurpose = purpose;
        _pendingAddress = _pointers[channel];
        if (TPath.Aga) _pendingFetchMode = _fetchMode;
        _pendingOutputCycle = outputCycle;
#if LIGHTWEIGHT_DIAGNOSTICS
        LastInputCycle = cycle;
#endif
    }

    private void CompleteOutput<TPath>(long cycle, LightweightA500Machine machine)
        where TPath : struct, ILightweightExecutionPath
    {
        var channel = _pendingChannel;
        var purpose = _pendingPurpose;
        var address = _pendingAddress;
        var mode = TPath.Aga ? _pendingFetchMode : 0;
        var bits = mode == 0 ? 16 : mode == 3 ? 64 : 32;
        var payload = TPath.Aga ? machine.ReadAgaBitplane(address, mode) : machine.ReadChipWordBus(address);
        var value = (ushort)(payload >> (bits - 16));
        _hasPendingOutput = false;
        _pendingOutputCycle = long.MaxValue;

        ref var state = ref _channels[channel];
        switch (purpose)
        {
            case WordPurpose.ControlPos:
                WriteControlWord(ref state, true, value, machine);
                machine.OnSpriteDmaControlWordOutput(channel, true, value, cycle);
                break;
            case WordPurpose.ControlCtl:
                WriteControlWord(ref state, false, value, machine);
                machine.OnSpriteDmaControlWordOutput(channel, false, value, cycle);
                break;
            case WordPurpose.DataA:
                state.DataA = value;
                if (TPath.Aga) machine.OnSpriteWideOutput(channel, true, payload, bits, cycle);
                else machine.OnSpriteDmaDataAOutput(channel, value, cycle);
                break;
            case WordPurpose.DataB:
                state.DataB = value;
                if (TPath.Aga) machine.OnSpriteWideOutput(channel, false, payload, bits, cycle);
                else machine.OnSpriteDmaDataBOutput(channel, value, cycle);
                break;
        }

        var pointer = MaskAddress(address + (uint)(bits / 8));
        _pointers[channel] = pointer;
        machine.SetSpritePointerFromDma(channel, pointer);
        LastOutputCycle = cycle;
#if LIGHTWEIGHT_DIAGNOSTICS
        LastChannel = channel;
        LastWord = purpose is WordPurpose.ControlPos or WordPurpose.DataA ? 0 : 1;
        LastAddress = address;
#endif
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool SampleSlotComparators(ref ChannelState state, int line, bool fieldReload)
    {
        // Stop and field reload select both control slots even when the
        // first word is denied. Other lines start data only on VSTART.
        var control = fieldReload || line == GetVerticalStop(in state);
        state.ControlPairRaster = control ? (ushort)line : (ushort)0;
        if (control) state.Active = false;
        else if (line == GetVerticalStart(in state)) state.Active = true;
        return control;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteControlWord(ref ChannelState state, bool pos, ushort value, LightweightA500Machine machine)
    {
        var line = machine.BeamLine;
        var comparisonsEnabled = line > machine.SpriteControlReloadLine;
        if (comparisonsEnabled) ApplyVerticalComparators(ref state, line);
        if (pos) state.Pos = value;
        else state.Ctl = value;
        if (comparisonsEnabled) ApplyVerticalComparators(ref state, line);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ApplyVerticalComparators(ref ChannelState state, int line)
    {
        if (line == GetVerticalStop(in state)) state.Active = false;
        else if (line == GetVerticalStart(in state)) state.Active = true;
    }

    private void CompareWithDmaDisabled(LightweightA500Machine machine)
    {
        var relative = machine.BeamColorClock - FirstInputHorizontal;
        if ((uint)relative <= LastInputHorizontal - FirstInputHorizontal &&
            (relative & 3) == 0 && machine.BeamLine > machine.SpriteControlReloadLine)
        {
            SampleSlotComparators(ref _channels[relative >> 2], machine.BeamLine, false);
        }
    }

    private bool HasVerticalControls()
    {
        foreach (ref readonly var state in _channels.AsSpan())
        {
            if ((state.Pos & 0xFF00) != 0 || (state.Ctl & _verticalControlMask) != 0) return true;
        }
        return false;
    }

    private void RescheduleAfterWrite(long cycle, LightweightA500Machine machine, bool enabled)
    {
        // Disabled DMA still compares the vertical controls at the channel's
        // first slot. An idle machine with no programmed positions has no
        // matching rows outside vertical blank.
        if (!enabled) _nextInputCycle = long.MaxValue;
        if (enabled || HasVerticalControls())
        {
            ScheduleInputAfter(Math.Max(cycle, _firstFieldInputCycle - 1), machine, firstWordOnly: !enabled);
        }
        PublishNextCycle();
    }

    internal void OnBeamSyncChanged(long cycle, LightweightA500Machine machine)
    {
        _beamHeld = !machine.BeamSyncRunning;
        _beamOffset = machine.BeamCycleOffset;
        _nextInputCycle = long.MaxValue;
        if (!_beamHeld)
        {
            _firstFieldInputCycle = (cycle & ~1L) - machine.BeamColorClock * 2 + Math.Max(0, machine.SpriteControlReloadLine - machine.BeamLine) *
                machine.LineCycles + FirstInputHorizontal * 2;
            RescheduleAfterWrite(cycle, machine, IsDmaEnabled(machine.Dmacon));
        }
        PublishNextCycle();
    }

    private void ScheduleInputAfter(long cycle, LightweightA500Machine machine, bool firstWordOnly)
    {
        // Register writes, sync recovery and field setup use this cold entry.
        // The active CCK path retains its already selected fitted traits.
        if (machine.IsEcsAgnus) ScheduleInputAfter<EcsExecutionPath>(cycle, machine, firstWordOnly);
        else ScheduleInputAfter<OcsExecutionPath>(cycle, machine, firstWordOnly);
    }

    private void ScheduleInputAfter<TPath>(long cycle, LightweightA500Machine machine, bool firstWordOnly = false)
        where TPath : struct, ILightweightExecutionPath
    {
        if (_beamHeld) return;
        var candidate = LightweightBusArbiter.AlignToSlot(cycle + 1);
        var horizontal = TPath.EnhancedDisplay && machine.IsEcsAgnus
            ? (int)((candidate - machine.LineStartCycle) / 2 % machine.ColorClocksPerLine)
            : LightweightBusArbiter.GetHorizontal(candidate - _beamOffset);
        var lineStart = candidate -
            ((long)horizontal * LightweightClock.CpuCyclesPerColorClock);
        var inputHorizontal = Math.Max(horizontal, FirstInputHorizontal);
        if (firstWordOnly)
        {
            inputHorizontal = ((inputHorizontal - FirstInputHorizontal + 3) & ~3) + FirstInputHorizontal;
        }
        else if ((inputHorizontal & 1) == 0)
        {
            inputHorizontal++;
        }
        if (inputHorizontal > LastInputHorizontal)
        {
            lineStart += TPath.EnhancedDisplay ? machine.LineCycles : LightweightClock.CpuCyclesPerLine;
            inputHorizontal = FirstInputHorizontal;
        }

        var next = lineStart +
            ((long)inputHorizontal * LightweightClock.CpuCyclesPerColorClock);
        _nextInputCycle = Math.Min(_nextInputCycle, next);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void PublishNextCycle()
        => NextCycle = Math.Min(_fetchModeCycle, Math.Min(
            _nextInputCycle,
            _hasPendingOutput ? _pendingOutputCycle : long.MaxValue));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GetVerticalStart(in ChannelState state)
        => (state.Pos >> 8) | ((state.Ctl & 0x0004) << 6) |
            ((state.Ctl & _verticalStartExtensionBit) << 3);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GetVerticalStop(in ChannelState state)
        => (state.Ctl >> 8) | ((state.Ctl & 0x0002) << 7) |
            ((state.Ctl & _verticalStopExtensionBit) << 4);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsDmaEnabled(ushort dmacon)
        => (dmacon & (DmaconMaster | DmaconSprite)) ==
            (DmaconMaster | DmaconSprite);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint MaskAddress(uint address)
        => address & _addressMask;

    private partial struct ChannelState
    {
        internal ushort Pos;
        internal ushort Ctl;
        internal ushort DataA;
        internal ushort DataB;
        internal ushort ControlPairRaster;
        internal bool Active;
    }
}
