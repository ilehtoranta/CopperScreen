// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using Copper68k;

namespace CopperMod.Amiga.Lightweight;

// Constructed only for data watchpoints. Always delegate actual access,
// contention, wrap and host service handling to the fitted board. Deliberately
// expose no direct RAM window that could bypass the watch.
internal abstract class LightweightObservedBus(IM68kBus bus, LightweightDebugger debugger) : IM68kBus
{
    public byte ReadByte(uint address, ref long cycle, M68kBusAccessKind kind)
    {
        var value = bus.ReadByte(address, ref cycle, kind);
        debugger.Observe(address, value, 1, kind, cycle);
        return value;
    }
    public ushort ReadWord(uint address, ref long cycle, M68kBusAccessKind kind)
    {
        var value = bus.ReadWord(address, ref cycle, kind);
        debugger.Observe(address, value, 2, kind, cycle);
        return value;
    }
    public uint ReadLong(uint address, ref long cycle, M68kBusAccessKind kind)
    {
        var value = bus.ReadLong(address, ref cycle, kind);
        debugger.Observe(address, value, 4, kind, cycle);
        return value;
    }
    public void WriteByte(uint address, byte value, ref long cycle, M68kBusAccessKind kind)
    {
        bus.WriteByte(address, value, ref cycle, kind);
        debugger.Observe(address, value, 1, kind, cycle);
    }
    public void WriteWord(uint address, ushort value, ref long cycle, M68kBusAccessKind kind)
    {
        bus.WriteWord(address, value, ref cycle, kind);
        debugger.Observe(address, value, 2, kind, cycle);
    }
    public void WriteLong(uint address, uint value, ref long cycle, M68kBusAccessKind kind)
    {
        bus.WriteLong(address, value, ref cycle, kind);
        debugger.Observe(address, value, 4, kind, cycle);
    }
    public void ResetExternalDevices(long cycle) => bus.ResetExternalDevices(cycle);
    public bool HasHostGateway(uint address) => bus.HasHostGateway(address);
    public M68kHostGatewayInvocation InvokeHostGateway(uint pc, uint token, M68kCpuState state)
        => bus.InvokeHostGateway(pc, token, state);
    public bool TryInvokeHostGateway(uint pc, uint token, M68kCpuState state)
        => bus.TryInvokeHostGateway(pc, token, state);
}

internal sealed class LightweightObservedClassicBus(LightweightA500Machine board, LightweightDebugger observer)
    : LightweightObservedBus(board, observer), IM68000BusCycleTiming
{
    private readonly IM68000BusCycleTiming _timing = board;
    public int M68000BusCycleStartDelay => _timing.M68000BusCycleStartDelay;
    public bool RequiresExactM68000PipelineFallback => _timing.RequiresExactM68000PipelineFallback;
    public M68000BusAccessTiming GetM68000BusAccessTiming(uint address, M68kOperandSize size,
        M68kBusAccessKind kind, bool write, long request, long completed)
        => _timing.GetM68000BusAccessTiming(address, size, kind, write, request, completed);
}

internal sealed class LightweightObservedAcceleratorBus(LightweightAcceleratorBus bridge, LightweightDebugger observer)
    : LightweightObservedBus(bridge, observer), IM68EC020WrappingBus, IM68kCodeReader, IM68kJitBus,
        IM68kStablePhysicalAddressMap, IM68kFixedPhysicalAddressMap
{
    private readonly LightweightAcceleratorBus _bridge = bridge;
    public bool WrapsM68EC020Operands => _bridge.WrapsM68EC020Operands;
    public bool IsCpuPhysicalAddressMapped(uint address, int bytes, M68kBusAccessKind kind)
        => _bridge.IsCpuPhysicalAddressMapped(address, bytes, kind);
    public bool TryGetCpuPhysicalAddressMappedRange(M68kBusAccessKind kind, out uint first, out uint last)
        => _bridge.TryGetCpuPhysicalAddressMappedRange(kind, out first, out last);
    public uint CpuPhysicalAddressMapGeneration => _bridge.CpuPhysicalAddressMapGeneration;
    public event Action<uint, int>? JitCodeRangeWritten
    { add => _bridge.JitCodeRangeWritten += value; remove => _bridge.JitCodeRangeWritten -= value; }
    public bool IsJitCodeAddress(uint address, int bytes, M68kBusAccessKind kind)
        => _bridge.IsJitCodeAddress(address, bytes, kind);
    public bool IsJitReadOnlyCodeAddress(uint address, int bytes, M68kBusAccessKind kind)
        => _bridge.IsJitReadOnlyCodeAddress(address, bytes, kind);
    public ushort ReadJitCodeWord(uint address) => _bridge.ReadJitCodeWord(address);
    public uint GetJitCodePageGeneration(uint address) => _bridge.GetJitCodePageGeneration(address);
    public bool JitCodeRangeGenerationMatches(uint address, int bytes, uint start, uint end)
        => _bridge.JitCodeRangeGenerationMatches(address, bytes, start, end);
    public bool TryCaptureJitCodeSnapshot(uint root, int bytes, out M68kJitCodeSnapshot snapshot)
        => _bridge.TryCaptureJitCodeSnapshot(root, bytes, out snapshot);
    public bool CanCaptureJitCodeSnapshot(uint root, int bytes) => _bridge.CanCaptureJitCodeSnapshot(root, bytes);
    public ushort ReadHostWord(uint address) => _bridge.ReadHostWord(address);
}
