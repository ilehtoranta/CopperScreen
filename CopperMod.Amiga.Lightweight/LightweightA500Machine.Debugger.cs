// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using Copper68k;

namespace CopperMod.Amiga.Lightweight;

public readonly record struct LightweightPlaneView(uint Pointer, ushort Data);
public readonly record struct LightweightSpriteView(uint Pointer, ushort Pos, ushort Ctl, ushort DataA, ushort DataB, bool Active);
public readonly record struct LightweightAudioView(uint Location, uint Address, int Length, int Remaining, int Period,
    int Volume, sbyte Sample, bool Enabled, string State, long NextSample, long DmaOutputCycle);
public readonly record struct LightweightCiaView(byte Mask, byte Interrupts, ushort TimerA, ushort TimerB, uint Tod)
{
    public byte PortA { get; init; }
    public byte PortB { get; init; }
    public byte DirectionA { get; init; }
    public byte DirectionB { get; init; }
}
public readonly record struct LightweightGayleView(byte CardStatus, byte InterruptRequest, byte InterruptEnable,
    byte Configuration, LightweightAtaView? Drive);
public readonly record struct LightweightAtaView(byte Command, byte Status, byte Error, bool Interrupt, bool ReadOnly,
    byte Device, byte Count, byte Sector, byte CylinderLow, byte CylinderHigh, int PioOffset, int PioLength, long NextCycle)
{
    public int BufferedWriteBytes { get; init; }
}
public readonly record struct LightweightAdvancedCpuView(uint Fpcr, uint Fpsr, uint Fpiar, uint Tc, uint Srp, uint Urp,
    uint Itt0, uint Itt1, uint Dtt0, uint Dtt1, uint Status, string[] FloatingRegisters);
public sealed record LightweightChipsetView(
    ushort[] Registers, int[] Palette, LightweightPlaneView[] Planes, LightweightSpriteView[] Sprites,
    LightweightAudioView[] Audio, LightweightCiaView CiaA, LightweightCiaView CiaB, uint Copper1, uint Copper2,
    bool BlitterBusy, uint[] BlitterPointers, long NextBlitterCycle, int Ipl, uint DiskPointer)
{
    public LightweightCd32View? Cd32 { get; init; }
    public LightweightGayleView? Gayle { get; init; }
    public ushort Read(int offset) => Registers[(offset & 510) >> 1];
}

internal sealed partial class LightweightVideo
{
    internal int InspectorPixelsPerClock => 2 * _outputScale;
    internal int[] InspectPalette(bool aga) => (aga ? _agaPalette : _palette).AsSpan(0, aga ? 256 : 32).ToArray();
}

public sealed partial class LightweightA500Machine
{
    private LightweightDebugger? _debugger;

    public LightweightDebugger OpenDebugger()
    {
        ThrowIfDisposed();
        return _debugger ??= new(this);
    }

    internal void DetachDebugger(bool observed)
    {
        if (!_disposed && observed) SwitchDebugBus(null);
        _clock.TraceOutputs(false);
        _debugger = null;
    }

    internal void RecordInspectorOutputs(bool enabled) => _clock.TraceOutputs(enabled);

    internal int InspectorPixelsPerColorClock => _video.InspectorPixelsPerClock;
    internal void TracePaula(long cycle) => _debugger!.Sample(_paula.InspectLevels(cycle));

    internal void TraceDma(LightweightDmaOwner owner, uint? address = null, ulong value = 0, int bits = 0, int channel = -1)
        => _debugger!.Transfer(owner, address, value, bits, channel);

    internal void TraceCopper(uint address, ushort first, ushort second, bool wrote)
        => _debugger!.Copper(address, first, second, wrote);

    internal void SwitchDebugBus(LightweightDebugger? observer)
    {
        ThrowIfDisposed();
        IM68kBus port = (IM68kBus?)_acceleratorBus ?? this;
        if (observer != null)
            port = _acceleratorBus is { } bridge ? new LightweightObservedAcceleratorBus(bridge, observer)
                : new LightweightObservedClassicBus(this, observer);
        var original = _cpu;
        var replacement = CreateCpu(port);
        try
        {
            M68kCheckpoint.Restore(replacement, M68kCheckpoint.Capture(original));
            _cpu = replacement;
            _batchCpu = (IM68kBatchCore)replacement;
            BindCpuTiming();
        }
        catch
        {
            _cpu = original;
            _batchCpu = (IM68kBatchCore)original;
            replacement.Dispose();
            throw;
        }
        original.Dispose();
    }

    // Same phases as ExecuteFrameCore. Interrupt entry is its own stop so
    // stepping never executes the first instruction of a handler invisibly.
    internal bool DebugInstruction()
    {
        ThrowIfDisposed();
        var state = Cpu;
        if (state.Halted)
        {
            var end = NextFrameCycle;
            AdvanceHardwareTo(end);
            SynchronizeCpuToBoardCycle(end);
            return false;
        }
        if (state.Stopped)
        {
            var end = NextFrameCycle;
            var target = ((state.StatusRegister >> 8) & 7) >= 6 ? end : ClampCpuBatchTarget(end);
            AdvanceHardwareTo(target);
            SynchronizeCpuToBoardCycle(target);
            _ = DispatchPendingCpuInterrupt();
            return false;
        }
        if (DispatchPendingCpuInterrupt()) return false;
        var start = state.Cycles;
        _cpu.ExecuteInstruction();
        if (state.Cycles < start || state.Cycles == start &&
            (CpuModel != M68kCpuModel.M68EC020 || state.ProgramCounter == state.LastInstructionProgramCounter))
            throw new InvalidOperationException("The CPU did not advance while stepping.");
        AdvanceHardwareTo(ToBoardCycle(state.Cycles));
        return true;
    }

    public LightweightAdvancedCpuView InspectAdvancedCpu()
    {
        ThrowIfDisposed();
        var fpu = Cpu.M68040Fpu;
        var mmu = Cpu.M68040Mmu;
        return new(fpu.Fpcr, fpu.Fpsr, fpu.Fpiar, mmu.TranslationControl, mmu.SupervisorRootPointer, mmu.UserRootPointer,
            mmu.InstructionTransparentTranslation0, mmu.InstructionTransparentTranslation1,
            mmu.DataTransparentTranslation0, mmu.DataTransparentTranslation1, mmu.Status,
            fpu.FP.Select(x => $"{x.SignExponent:X4}:{x.Significand:X16}").ToArray());
    }

    // Keep debugger reads separate from instruction-fetch optimizations.
    // Probe only memory and explicitly supported, non-strobing device ports.
    internal bool TryInspectCodeWord(uint address, out ushort value)
    {
        if (_fmv?.ContainsBoardAddress(address) == true)
        {
            var offset = address - _fmv.ConfiguredBase;
            if (offset is < 0x40000 or >= 0x80000)
            {
                value = (ushort)_fmv.Read(offset, 2, Cycle, strobe: false);
                return true;
            }
        }
        return TryPeekInstructionWord(address, out value);
    }

    internal bool TryInspectWord(uint address, out ushort value)
    {
        if (address > 0xffffff) return TryPeekInstructionWord(address, out value);
        if (_fmv?.ContainsBoardAddress(address) == true)
            value = (ushort)_fmv.Read(address - _fmv.ConfiguredBase, 2, Cycle, strobe: false);
        else if (IsAkikoAddress(address))
            value = (ushort)_akiko!.Read(address, 2, Cycle, strobe: false);
        else if (_a1200Io is not null && IsA1200IoAddress(address))
            value = _a1200Io.ReadWord(address, Cycle, strobe: false);
        else if (IsCustomAddress(address))
            value = PeekCustomWord((ushort)address);
        else if (DecodeCiaSelect(address) is var select && select != CiaSelect.None)
        {
            var reg = CiaRegister(address);
            var unused = _akiko is null ? 0xff : 0;
            var high = (select & CiaSelect.B) == 0 ? unused : PeekCiaRegister(false, reg);
            var low = (select & CiaSelect.A) == 0 ? unused : PeekCiaRegister(true, reg);
            value = (ushort)((high << 8) | low);
        }
        else if (_rtc is not null && LightweightRealTimeClock.ContainsAddress(address))
            value = ReadWordRaw(address);
        else if (TryPeekInstructionWord(address, out value)) return true;
        else if (_autoconfig is { } bus &&
                 (bus.TryReadByte(address, out var first) || bus.TryReadConfiguredByte(address, out first)))
            value = (ushort)((first << 8) | ReadExpansionByte(address + 1));
        else return false;
        return true;
    }

    private byte PeekCiaRegister(bool a, int register)
    {
        var chip = (a ? _ciaA : _ciaB).CopyForInspection();
        return chip.ReadRegister(register, ReadCiaPins(a, register, Cycle), Cycle, out _);
    }

    internal ushort PeekCustomWord(ushort address, LightweightPotentiometers? pots = null)
    {
        var offset = (ushort)(address & 0x1fe);
        if (offset == LightweightRegisters.Dskbytr)
        {
            // Disk serial state, including the idle separator, is a value.
            // Project the current byte without acknowledging the live latch.
            var serial = _diskSerial;
            serial.AdvanceIdle(Cycle, this);
            return serial.ReadByteStatus(_registers, _diskDma.Active);
        }
        if (offset is 0x012 or 0x014 or 0x016)
        {
            pots ??= _pots.CopyForInspection();
            var control = _registers.Read(0x034);
            var pins = ReadControllerPotPins(control);
            return offset == 0x016 ? pots.ReadPins(Cycle, pins, control) :
                pots.ReadCounters((offset - 0x012) / 2, Cycle, pins);
        }
        // Other readable registers have non-consuming raw reads, including
        // CLXDAT. Show the register latch for write-only controls.
        return offset is <= 0x01e or 0x07c or LightweightRegisters.Hhposr
            ? ReadWordRaw(0xdff000u | offset) : GetCustomRegister(offset);
    }

    internal LightweightChipsetView GetInspectorView()
    {
        ThrowIfDisposed();
        LightweightCiaView Cia(bool a)
        {
            var chip = (a ? _ciaA : _ciaB).CopyForInspection();
            chip.AdvanceTo(Cycle);
            return new(chip.InterruptMask, (byte)(chip.PendingInterrupts | (chip.InterruptAsserted ? 128 : 0)),
                chip.TimerACounter, chip.TimerBCounter, chip.TodCounter)
            {
                PortA = chip.ReadPort(0, ReadCiaPins(a, 0, Cycle), Cycle),
                PortB = chip.ReadPort(1, ReadCiaPins(a, 1, Cycle), Cycle),
                DirectionA = chip.ReadDataDirection(0), DirectionB = chip.ReadDataDirection(1)
            };
        }
        var words = new ushort[256];
        var pots = _pots.CopyForInspection();
        for (var i = 0; i < words.Length; i++) words[i] = PeekCustomWord((ushort)(i * 2), pots);
        var planes = new LightweightPlaneView[IsAga ? 8 : 6];
        for (var i = 0; i < planes.Length; i++)
            planes[i] = new(GetLiveBitplanePointer(i), GetBitplaneDataLatch(i));
        var sprites = new LightweightSpriteView[8];
        for (var i = 0; i < sprites.Length; i++)
            sprites[i] = new(GetLiveSpritePointer(i), GetSpriteDmaPos(i), GetSpriteDmaCtl(i),
                GetSpriteDmaDataA(i), GetSpriteDmaDataB(i), IsSpriteDmaActive(i));
        var audio = new LightweightAudioView[4];
        for (var i = 0; i < audio.Length; i++)
        {
            var ch = GetPaulaChannelSnapshot(i);
            audio[i] = new(ch.Location, ch.CurrentAddress, ch.LengthWords, ch.RemainingWords, ch.Period,
                ch.Volume, ch.CurrentSample, ch.DmaEnabled, ch.State.ToString(), ch.NextSampleCycle, ch.DmaOutputCycle);
        }
        return new(words, _video.InspectPalette(IsAga), planes, sprites, audio, Cia(true), Cia(false),
            GetCopperListPointer(false), GetCopperListPointer(true), _blitter.Busy,
            [GetBlitterPointer(0x50), GetBlitterPointer(0x4c), GetBlitterPointer(0x48), GetBlitterPointer(0x54)],
            _blitter.NextCycle, _interruptPinLevel, GetDiskPointer())
        {
            Cd32 = InspectCd32(),
            Gayle = _akiko is null ? _a1200Io?.InspectGayle() : null
        };
    }
}

internal sealed partial class LightweightPaulaAudio
{
    internal LightweightPaulaLevels InspectLevels(long cycle)
    {
        short Level(int channel) => (short)(_channels[channel].CurrentSample * _channels[channel].Volume);
        return new(cycle, Level(0), Level(1), Level(2), Level(3));
    }
}

internal sealed partial class LightweightPotentiometers
{
    internal LightweightPotentiometers CopyForInspection()
    {
        // Reads lazily advance the counters and pins. Never advance the
        // hardware for an inspector read, even at the same board cycle.
        var pots = new LightweightPotentiometers
        {
            _connected = _connected, _started = _started, _lastLine = _lastLine,
            _releaseLine = _releaseLine, _pins = _pins, _drivenHigh = _drivenHigh
        };
        _thresholds.CopyTo(pots._thresholds, 0);
        _counts.CopyTo(pots._counts, 0);
        return pots;
    }
}

internal sealed partial class LightweightCia
{
    // Timers are lazily advanced. Also isolate PRB pulses, the TOD latch,
    // serial events and ICR acknowledgement while projecting a register.
    internal LightweightCia CopyForInspection()
    {
        var copy = (LightweightCia)MemberwiseClone();
        copy._registers = (byte[])_registers.Clone();
        copy._timerA = _timerA.CopyForInspection();
        copy._timerB = _timerB.CopyForInspection();
        return copy;
    }

    private sealed partial class CiaTimer
    {
        internal CiaTimer CopyForInspection() => (CiaTimer)MemberwiseClone();
    }
}

internal sealed partial class LightweightA1200Io
{
    internal LightweightGayleView InspectGayle() => new(PeekByte(GayleCardStatus),
        InterruptRequest, InterruptEnable, Configuration, _ide?.InspectTaskFile());
}

internal sealed partial class LightweightAtaDrive
{
    // Show the actual task file, including the last command and the
    // addresses hidden by BSY. Never read the data port to infer progress.
    internal LightweightAtaView InspectTaskFile() => new(_command, _status, _error, InterruptAsserted,
        _media.ReadOnly, _device, _count, _sector, _low, _high, _pioAt, _pioLength, NextCycle)
    {
        BufferedWriteBytes = _writing && (_status & 0x80) != 0 ? _pioLength - _pioAt : 0
    };
}
