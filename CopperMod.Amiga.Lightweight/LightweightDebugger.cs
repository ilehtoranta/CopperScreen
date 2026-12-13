// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using Copper68k;

namespace CopperMod.Amiga.Lightweight;

public enum LightweightDebugCommand { StepInto, StepOver, StepOut, Frame, Continue }
public enum LightweightDebugStop { Step, Frame, Breakpoint, Watchpoint, Halted, Stopped, Limit }
public enum LightweightDmaOwner { Copper, Bitplane, Disk, Audio, Sprite, Blitter }
[Flags]
public enum LightweightWatchKind { Read = 1, Write = 2, Both = Read | Write }

/// <summary>Four pre-mix Paula levels (signed 8-bit DAC times the hardware volume).</summary>
public readonly record struct LightweightPaulaLevels(long Cycle, short Aud0, short Aud1, short Aud2, short Aud3)
{
    public short this[int channel] => channel switch
    {
        0 => Aud0, 1 => Aud1, 2 => Aud2, 3 => Aud3,
        _ => throw new ArgumentOutOfRangeException(nameof(channel))
    };
}

public readonly record struct LightweightWatchpoint(uint Address, int Length, LightweightWatchKind Kind);
public readonly record struct LightweightBusHit(uint Pc, uint Address, uint Value, int Bytes, LightweightWatchKind Kind, long Cycle);
public readonly record struct LightweightBeamPosition(long Cycle, long Field, int Line, int ColorClock);
public readonly record struct LightweightDmaTransfer(LightweightBeamPosition Beam, LightweightDmaOwner Owner,
    uint? Address, ulong Data, int Bits, int Channel);
public readonly record struct LightweightCopperInstruction(uint Address, ushort First, ushort Second)
{
    public bool IsMove => (First & 1) == 0;
    public string Operation => IsMove ? "MOVE" : (Second & 1) != 0 ? "SKIP" : "WAIT";
    public override string ToString() => IsMove
        ? $"{Address:X6}  MOVE  #${Second:X4},${0xdff000 | (First & 510):X6}"
        : $"{Address:X6}  {Operation}  V{First >> 8:D3} H{First & 254:D3} mask ${Second:X4}";
}
public readonly record struct LightweightCopperExecution(
    LightweightBeamPosition Beam, LightweightCopperInstruction Instruction, bool WroteRegister);
public readonly record struct LightweightInstructionExecution(
    LightweightBeamPosition Beam, uint Pc, ushort Opcode, ushort StatusRegister, long CpuCycles);

/// <summary>
/// Debugger attached to the machine's execution owner. Run and inspect only on
/// that owner, between instructions. No background execution or implicit reads
/// from device I/O. Detach to release all probes and the observed CPU bus.
/// </summary>
public sealed class LightweightDebugger : IDisposable
{
    private readonly LightweightA500Machine _machine;
    private readonly HashSet<uint> _breakpoints = [];
    private LightweightWatchpoint[] _watches = [];
    private bool _disposed;
    private uint? _resumePc;
    private Ring<LightweightInstructionExecution>? _instructions;
    private Ring<LightweightDmaTransfer>? _dma;
    private Ring<LightweightCopperExecution>? _copper;
    private Ring<LightweightPaulaLevels>? _levels;
    private uint _issuingPc;

    internal LightweightDebugger(LightweightA500Machine machine) => _machine = machine;
    public bool HasStops => _breakpoints.Count != 0 || _watches.Length != 0;
    public bool Recording => _instructions != null;
    public LightweightBusHit? LastBusHit { get; private set; }
    public LightweightDebugStop LastStop { get; private set; } = LightweightDebugStop.Step;
    public IReadOnlyCollection<uint> Breakpoints => _breakpoints.ToArray();
    public IReadOnlyList<LightweightWatchpoint> Watchpoints => Array.AsReadOnly(_watches);
    public LightweightInstructionExecution[] RecentInstructions(int count = 128) => _instructions?.Latest(count) ?? [];
    public LightweightDmaTransfer[] RecentTransfers(int count = 128) => _dma?.Latest(count) ?? [];
    public LightweightCopperExecution[] RecentCopper(int count = 128) => _copper?.Latest(count) ?? [];
    /// <summary>Return the retained events for one field, in execution order.</summary>
    public LightweightDmaTransfer[] TransfersInField(long field) => _dma?.InField(field, static t => t.Beam.Field) ?? [];
    public LightweightCopperExecution[] CopperInField(long field) => _copper?.InField(field, static t => t.Beam.Field) ?? [];
    /// <summary>While tracing, sample the audio outputs every 64 motherboard cycles.</summary>
    public LightweightPaulaLevels[] RecentPaula(int count = 4096) => _levels?.Latest(count) ?? [];
    public int PixelsPerColorClock => _machine.InspectorPixelsPerColorClock;
    public LightweightBeamPosition Beam => new(_machine.Cycle, _machine.CompletedFrames, _machine.BeamLine, _machine.BeamColorClock);

    // A7 holds the active bank. The CPU's other stack registers hold the
    // values saved at the last bank switch. The 68060 treats M as software state.
    internal int StackBank(ushort status)
    {
        if ((status & M68kCpuState.Supervisor) == 0) return 0;
        return _machine.CpuModel == M68kCpuModel.M68060 ? M68kCpuState.Supervisor : status & 0x3000;
    }

    public void SetBreakpoint(uint pc, bool enabled)
    {
        Check();
        if ((pc & 1) != 0) throw new ArgumentOutOfRangeException(nameof(pc), "Instruction addresses must be even.");
        pc = _machine.NormalizeCpuAddress(pc);
        if (enabled) _breakpoints.Add(pc);
        else
        {
            _breakpoints.Remove(pc);
            if (_resumePc == pc) _resumePc = null;
        }
    }

    public void SetWatchpoints(ReadOnlySpan<LightweightWatchpoint> watches)
    {
        Check();
        if (watches.Length > 256) throw new ArgumentOutOfRangeException(nameof(watches));
        var selected = watches.ToArray();
        foreach (var w in selected)
        {
            if (w.Length <= 0 || w.Kind is < LightweightWatchKind.Read or > LightweightWatchKind.Both ||
                (ulong)w.Address + (uint)w.Length > (ulong)_machine.NormalizeCpuAddress(uint.MaxValue) + 1)
                throw new ArgumentOutOfRangeException(nameof(watches), "Invalid physical memory range or watch mode.");
        }
        if (_watches.Length == 0 != (selected.Length == 0))
            _machine.SwitchDebugBus(selected.Length > 0 ? this : null);
        _watches = selected;
        LastBusHit = null;
    }

    public void RecordTrace(int capacity, int? dmaCapacity = null)
    {
        Check();
        if ((uint)capacity > 262144) throw new ArgumentOutOfRangeException(nameof(capacity));
        if (dmaCapacity is < 1 or > 262144) throw new ArgumentOutOfRangeException(nameof(dmaCapacity));
        _dma = capacity == 0 ? null : new(dmaCapacity ?? capacity);
        _levels = capacity == 0 ? null : new(Math.Min(capacity, 4096));
        _copper = capacity == 0 ? null : new(capacity);
        _instructions = capacity == 0 ? null : new(capacity);
        _machine.RecordInspectorOutputs(capacity > 0);
    }

    // A cold reset starts field zero again. Keep the user's stop conditions
    // and trace capacities, but no hits, resume exception or samples from
    // the old clock. The guest RESET instruction does not restart this clock.
    internal void OnColdReset()
    {
        _resumePc = null;
        _issuingPc = 0;
        LastBusHit = null;
        LastStop = LightweightDebugStop.Step;
        _instructions?.Clear();
        _dma?.Clear();
        _copper?.Clear();
        _levels?.Clear();
    }

    internal void Transfer(LightweightDmaOwner owner, uint? address, ulong value, int bits, int channel)
        => _dma!.Add(new(Beam, owner, address, value, bits, channel));
    internal void Sample(LightweightPaulaLevels levels) => _levels!.Add(levels);
    internal void Copper(uint address, ushort first, ushort second, bool wrote)
        => _copper!.Add(new(Beam, new(address, first, second), wrote));
    internal void Observe(uint address, uint value, int bytes, M68kBusAccessKind kind, long cycle)
    {
        if (LastBusHit != null || kind is not (M68kBusAccessKind.CpuDataRead or M68kBusAccessKind.CpuDataWrite)) return;
        var access = kind == M68kBusAccessKind.CpuDataWrite ? LightweightWatchKind.Write : LightweightWatchKind.Read;
        address = _machine.NormalizeCpuAddress(address);
        foreach (var w in _watches)
        {
            if ((w.Kind & access) == 0) continue;
            for (var i = 0; i < bytes; i++)
            {
                var physical = _machine.NormalizeCpuAddress(unchecked(address + (uint)i));
                if (physical < w.Address || physical - w.Address >= (uint)w.Length) continue;
                LastBusHit = new(_issuingPc, address, value, bytes, access, cycle);
                return;
            }
        }
    }

    public bool TryPeekWord(uint address, out ushort value)
    {
        Check();
        address = _machine.NormalizeCpuAddress(address);
        value = 0;
        if ((address & 1) != 0) return false;
        return _machine.TryInspectWord(address, out value);
    }

    public M68kDisassembly? Disassemble(uint pc)
    {
        Check();
        if ((pc & 1) != 0) return null;
        Span<ushort> words = stackalloc ushort[M68kDisassembler.MaximumWords];
        var count = 0;
        for (; count < words.Length; count++)
            if (!_machine.TryInspectCodeWord(_machine.NormalizeCpuAddress(unchecked(pc + (uint)(count * 2))), out words[count])) break;
        return count == 0 ? null : M68kDisassembler.Decode(words[..count], pc, _machine.CpuModel);
    }

    public LightweightCopperInstruction[] ReadCopperList(uint address, int limit = 128)
    {
        Check();
        if ((address & 1) != 0 || (uint)limit > 4096) throw new ArgumentOutOfRangeException();
        var list = new List<LightweightCopperInstruction>();
        for (var i = 0; i < limit; i++, address = unchecked(address + 4))
        {
            var first = _machine.ReadChipWordDma(address);
            var second = _machine.ReadChipWordDma(unchecked(address + 2));
            list.Add(new(address, first, second));
            if (first == 0xffff && second == 0xfffe) break;
        }
        return list.ToArray();
    }

    public LightweightChipsetView InspectChipset()
    {
        Check();
        return _machine.GetInspectorView();
    }

    /// <summary>Returns after a bounded run. Continue returns each field so
    /// the desktop can process input, output and pause requests on its owner.</summary>
    public LightweightDebugStop Run(LightweightDebugCommand command, int instructionLimit = 1_000_000)
        => Run(command, null, null, instructionLimit);

    // One Step Over/Out can span multiple fields. The desktop must consume
    // each completed frame and PCM buffer before the next one replaces it.
    internal LightweightDebugStop Run(LightweightDebugCommand command, Action? prepareField,
        Action? completeField, int instructionLimit = 1_000_000)
    {
        Check();
        if (instructionLimit <= 0 || !Enum.IsDefined(command)) throw new ArgumentOutOfRangeException();
        var cpu = _machine.Cpu;
        var initialField = _machine.CompletedFrames;
        var activeField = initialField;
        var startingField = true;
        var startSp = cpu.A[7];
        var pc = _machine.NormalizeCpuAddress(cpu.ProgramCounter);
        var stackBank = StackBank(cpu.StatusRegister);
        var skipBreakpoint = _resumePc == pc || command != LightweightDebugCommand.Continue;
        _resumePc = null;
        LastBusHit = null;
        for (var step = 0; step < instructionLimit; step++)
        {
            pc = _machine.NormalizeCpuAddress(cpu.ProgramCounter);
            if (!skipBreakpoint && !cpu.Stopped && !cpu.Halted && _breakpoints.Contains(pc))
            {
                _resumePc = pc;
                return LastStop = LightweightDebugStop.Breakpoint;
            }
            if (startingField)
            {
                prepareField?.Invoke();
                startingField = false;
            }
            skipBreakpoint = false;
            _issuingPc = pc;
            var before = _instructions == null ? default : Beam;
            var sr = cpu.StatusRegister;
            var cycles = cpu.Cycles;
            var executed = _machine.DebugInstruction();
            if (executed)
                _instructions?.Add(new(before, pc, cpu.LastOpcode, sr, cpu.Cycles - cycles));
            if (activeField != _machine.CompletedFrames)
            {
                activeField = _machine.CompletedFrames;
                completeField?.Invoke();
                startingField = true;
            }
            if (LastBusHit.HasValue) return LastStop = LightweightDebugStop.Watchpoint;
            if (command == LightweightDebugCommand.StepOver)
            {
                // Memory can disagree with the instruction that was actually
                // prefetched. Follow a retired BSR/JSR only if it pushed its
                // return address. A fault or an interrupt is an ordinary step.
                if (executed && StackBank(cpu.StatusRegister) == stackBank &&
                    cpu.A[7] == unchecked(startSp - 4) &&
                    ((cpu.LastOpcode & 0xff00) == 0x6100 || (cpu.LastOpcode & 0xffc0) == 0x4e80))
                {
                    startSp = cpu.A[7];
                    command = LightweightDebugCommand.StepOut;
                    continue;
                }
                command = LightweightDebugCommand.StepInto;
            }
            if (command == LightweightDebugCommand.StepInto)
                return LastStop = cpu.Halted ? LightweightDebugStop.Halted :
                    cpu.Stopped ? LightweightDebugStop.Stopped : LightweightDebugStop.Step;
            if (command is LightweightDebugCommand.Continue or LightweightDebugCommand.Frame)
            {
                if (_machine.CompletedFrames != initialField) return LastStop = LightweightDebugStop.Frame;
                if (cpu.Halted) return LastStop = LightweightDebugStop.Halted;
                continue;
            }
            if (cpu.Halted || cpu.Stopped && _machine.CompletedFrames != initialField)
                return LastStop = cpu.Halted ? LightweightDebugStop.Halted : LightweightDebugStop.Stopped;
            if (!executed || StackBank(sr) != stackBank) continue;
            // Match the stack that issued the return. RTE can pop a frame
            // from the supervisor stack and leave an unrelated USP in A7.
            var changedBank = StackBank(cpu.StatusRegister) != stackBank;
            if (cpu.LastOpcode is not (0x4e75 or 0x4e74 or 0x4e77 or 0x4e73)) continue;
            if (changedBank ? cpu.LastOpcode == 0x4e73 : cpu.A[7] > startSp)
                return LastStop = LightweightDebugStop.Step;
        }
        return LastStop = LightweightDebugStop.Limit;
    }

    private void Check() => ObjectDisposedException.ThrowIf(_disposed, this);
    public void Dispose()
    {
        if (_disposed) return;
        _machine.DetachDebugger(_watches.Length != 0);
        _disposed = true;
        _instructions = null;
        _dma = null;
        _copper = null;
        _levels = null;
    }

    private sealed class Ring<T>(int capacity) where T : struct
    {
        private readonly T[] _items = new T[capacity];
        private int _next, _count;
        public void Clear() => _next = _count = 0;
        public void Add(T item)
        {
            _items[_next] = item;
            if (++_next == _items.Length) _next = 0;
            if (_count < _items.Length) _count++;
        }
        public T[] Latest(int count)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            return Copy(0, Math.Min(count, _count));
        }
        public T[] InField(long field, Func<T, long> fieldOf)
        {
            // Trace rings are in nondecreasing field order. Only called for stopped inspection.
            int Index(int offset) => (_next - 1 - offset + _items.Length) % _items.Length;
            var skip = 0;
            while (skip < _count && fieldOf(_items[Index(skip)]) > field) skip++;
            var end = skip;
            while (end < _count && fieldOf(_items[Index(end)]) == field) end++;
            return Copy(skip, end - skip);
        }
        private T[] Copy(int skip, int count)
        {
            if (count == 0) return [];
            var result = new T[count];
            var first = (_next - skip - count + _items.Length) % _items.Length;
            var chunk = Math.Min(count, _items.Length - first);
            _items.AsSpan(first, chunk).CopyTo(result);
            _items.AsSpan(0, count - chunk).CopyTo(result.AsSpan(chunk));
            return result;
        }
    }
}
