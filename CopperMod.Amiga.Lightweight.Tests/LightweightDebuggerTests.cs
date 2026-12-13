using Copper68k;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightDebuggerTests
{
    private static void Code(LightweightA500Machine machine, uint address, params ushort[] words)
    {
        var cycle = machine.Cycle;
        foreach (var word in words)
        {
            machine.WriteWord(address, word, ref cycle, M68kBusAccessKind.CpuDataWrite);
            address += 2;
        }
    }

    private static LightweightA500Machine Subroutine(M68kCpuModel model = M68kCpuModel.M68000,
        M68kExecutionMode mode = M68kExecutionMode.Interpreter)
    {
        var machine = new LightweightA500Machine(new() { CpuModel = model, CpuExecutionMode = mode });
        Code(machine, 0x1000, 0x610e, 0x7007, 0x4e72, 0x2700);
        Code(machine, 0x1010, 0x31fc, 0xbeef, 0x2000, 0x3438, 0x2000, 0x4e75);
        machine.Reset();
        return machine;
    }

    [Fact]
    public void IntoOverOutAndContinueUseActualStackAndStopBeforeBreakpoint()
    {
        using var machine = Subroutine();
        using var debugger = machine.OpenDebugger();
        var initial = machine.Cpu.A[7];
        Assert.Equal(0x1010u, debugger.Disassemble(0x1000)!.Value.Target);
        Assert.Equal(LightweightDebugStop.Step, debugger.Run(LightweightDebugCommand.StepInto));
        Assert.Equal(0x1010u, machine.Cpu.ProgramCounter);
        Assert.Equal(initial - 4, machine.Cpu.A[7]);
        debugger.RecordTrace(2);
        Assert.Equal(LightweightDebugStop.Step, debugger.Run(LightweightDebugCommand.StepOut));
        Assert.Equal(0x1002u, machine.Cpu.ProgramCounter);
        Assert.Equal(initial, machine.Cpu.A[7]);
        Assert.Equal(0xbeefu, machine.Cpu.D[2]);
        Assert.Equal(new uint[] { 0x1016, 0x101a }, debugger.RecentInstructions().Select(e => e.Pc));
        machine.Reset();
        debugger.SetBreakpoint(0x1010, true);
        Assert.Equal(LightweightDebugStop.Breakpoint, debugger.Run(LightweightDebugCommand.Continue));
        Assert.Equal(0x1010u, machine.Cpu.ProgramCounter);
        debugger.SetBreakpoint(0x1002, true);
        Assert.Equal(LightweightDebugStop.Breakpoint, debugger.Run(LightweightDebugCommand.Continue));
        Assert.Equal(0x1002u, machine.Cpu.ProgramCounter);
        Assert.Equal(0u, machine.Cpu.D[0]);
        debugger.SetBreakpoint(0x1010, false);
        debugger.SetBreakpoint(0x1002, false);
        machine.Reset();
        Assert.Equal(LightweightDebugStop.Step, debugger.Run(LightweightDebugCommand.StepOver));
        Assert.Equal(0x1002u, machine.Cpu.ProgramCounter);
        Assert.Equal(LightweightDebugStop.Frame, debugger.Run(LightweightDebugCommand.Frame));
        Assert.Equal(1, machine.CompletedFrames);
        Assert.Equal(7u, machine.Cpu.D[0]);
    }

    [Theory]
    [InlineData(M68kCpuModel.M68000)]
    [InlineData(M68kCpuModel.M68010)]
    [InlineData(M68kCpuModel.M68EC020)]
    [InlineData(M68kCpuModel.M68020)]
    [InlineData(M68kCpuModel.M68030)]
    [InlineData(M68kCpuModel.M68040)]
    [InlineData(M68kCpuModel.M68060)]
    [InlineData(M68kCpuModel.M68040, M68kExecutionMode.Jit)]
    public void DataWatchDoesNotConsumeFetchOrChangeHardware(M68kCpuModel model,
        M68kExecutionMode mode = M68kExecutionMode.Interpreter)
    {
        using var machine = Subroutine(model, mode);
        using var control = Subroutine(model, mode);
        using var observer = machine.OpenDebugger();
        observer.RecordTrace(64);
        observer.SetWatchpoints([new(0x1000, 2, LightweightWatchKind.Read), new(0x2001, 1, LightweightWatchKind.Both)]);
        Assert.Equal(LightweightDebugStop.Watchpoint, observer.Run(LightweightDebugCommand.Continue));
        var hit = observer.LastBusHit!.Value;
        Assert.Equal(LightweightWatchKind.Write, hit.Kind);
        Assert.Equal(0x1010u, hit.Pc);
        Assert.Equal(0x2000u, hit.Address);
        Assert.Equal(0xbeefu, hit.Value);
        Assert.Equal(LightweightDebugStop.Watchpoint, observer.Run(LightweightDebugCommand.Continue));
        Assert.Equal(LightweightWatchKind.Read, observer.LastBusHit!.Value.Kind);
        Assert.Equal(0x1016u, observer.LastBusHit.Value.Pc);
        observer.SetWatchpoints([]);
        Assert.Equal(LightweightDebugStop.Frame, observer.Run(LightweightDebugCommand.Frame));
        control.ExecuteFrame();
        Assert.Equal(control.Cycle, machine.Cycle);
        Assert.Equal(control.Cpu.ProgramCounter, machine.Cpu.ProgramCounter);
        Assert.Equal(control.Cpu.D, machine.Cpu.D);
        Assert.Equal(control.ChipRam.ToArray(), machine.ChipRam.ToArray());
        Assert.Equal(control.AudioSamples.ToArray(), machine.AudioSamples.ToArray());
        Assert.Equal(control.Framebuffer.ToArray(), machine.Framebuffer.ToArray());
    }

    [Fact]
    public void ScopeUsesIndependentSignedPaulaLevelsAndReleasesItsHistory()
    {
        using var machine = Subroutine();
        using var debugger = machine.OpenDebugger();
        Assert.Empty(debugger.RecentPaula());
        Assert.Equal(machine.FramebufferWidth, debugger.PixelsPerColorClock * 227);
        debugger.RecordTrace(6, dmaCapacity: 32);
        void Write(ushort register, ushort value)
        {
            machine.WriteCustomRegisterFromCopper(register, value, machine.Cycle);
            machine.AdvanceHardwareTo(machine.Cycle + 4);
        }
        for (var channel = 0; channel < 4; channel++)
        {
            Write((ushort)(0x0A6 + 16 * channel), 400);
            Write((ushort)(0x0A8 + 16 * channel), (ushort)(64 >> channel));
            Write((ushort)(0x0AA + 16 * channel), channel % 2 == 0 ? (ushort)0x4000 : (ushort)0x8000);
        }
        machine.AdvanceHardwareTo(machine.Cycle + 512);
        var points = debugger.RecentPaula();
        Assert.Equal(6, points.Length);
        Assert.Equal(320, points[^1].Cycle - points[0].Cycle);
        Assert.Equal(new LightweightPaulaLevels(points[^1].Cycle, 4096, -4096, 1024, -1024), points[^1]);
        debugger.RecordTrace(0);
        machine.AdvanceHardwareTo(machine.Cycle + 128);
        Assert.Empty(debugger.RecentPaula());
    }

    [Fact]
    public void ColdResetStartsFreshHistoryAndRetainsStopsEvenAtTheResetVector()
    {
        using var machine = Subroutine();
        using var debugger = machine.OpenDebugger();
        debugger.RecordTrace(1024);
        debugger.SetBreakpoint(0x1000, true);
        debugger.SetWatchpoints([new(0x2000, 2, LightweightWatchKind.Write)]);
        Assert.Equal(LightweightDebugStop.Breakpoint, debugger.Run(LightweightDebugCommand.Continue));
        machine.Reset();
        Assert.Equal(LightweightDebugStop.Breakpoint, debugger.Run(LightweightDebugCommand.Continue));
        Assert.Equal(LightweightDebugStop.Watchpoint, debugger.Run(LightweightDebugCommand.Continue));
        Assert.NotEmpty(debugger.RecentInstructions());
        Assert.NotNull(debugger.LastBusHit);
        machine.AdvanceHardwareTo(machine.Cycle + 313 * 454);
        debugger.Transfer(LightweightDmaOwner.Copper, 0x100, 5, 16, -1);
        debugger.Copper(0x100, 0x180, 0x123, true);
        Assert.NotEmpty(debugger.RecentPaula());
        Assert.NotEmpty(debugger.TransfersInField(1));
        Assert.NotEmpty(debugger.CopperInField(1));

        machine.Reset();
        Assert.True(debugger.Recording);
        Assert.Null(debugger.LastBusHit);
        Assert.Empty(debugger.RecentInstructions());
        Assert.Empty(debugger.RecentPaula());
        Assert.Empty(debugger.RecentTransfers());
        Assert.Empty(debugger.RecentCopper());
        Assert.Equal(LightweightDebugStop.Breakpoint, debugger.Run(LightweightDebugCommand.Continue));
        Assert.Equal(LightweightDebugStop.Watchpoint, debugger.Run(LightweightDebugCommand.Continue));
        Assert.Equal(0x2000u, debugger.LastBusHit!.Value.Address);
    }

    [Fact]
    public void RetainedTracesKeepOnlyTheRequestedFieldAcrossRingWrap()
    {
        using var machine = new LightweightA500Machine();
        using var debugger = machine.OpenDebugger();
        debugger.RecordTrace(6, dmaCapacity: 8);
        for (var n = 0; n < 4; n++)
        {
            for (var i = 0; i < 3; i++)
            {
                debugger.Transfer(LightweightDmaOwner.Copper, (uint)i, 5, 16, -1);
                debugger.Copper((uint)i, 0x180, 0x123, true);
            }
            if (n < 3) machine.AdvanceHardwareTo(machine.Cycle + 313 * 454);
        }
        Assert.Equal(3, machine.CompletedFrames);
        Assert.Empty(debugger.TransfersInField(0));
        Assert.Equal([1u, 2u], debugger.TransfersInField(1).Select(t => t.Address!.Value));
        Assert.Equal([0u, 1u, 2u], debugger.CopperInField(2).Select(e => e.Instruction.Address));
        Assert.Equal(3, debugger.TransfersInField(3).Length);
        Assert.Empty(debugger.CopperInField(4));
        Assert.Empty(debugger.CopperInField(1));
        debugger.RecordTrace(0);
        Assert.Empty(debugger.TransfersInField(3));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StepOverFollowsTheExecutedPrefetchEvenWhenChipRamWasOverwritten(bool callInPipe)
    {
        using var machine = new LightweightA500Machine();
        Code(machine, 0x1000, 0x4e71, callInPipe ? (ushort)0x610c : (ushort)0x7203, 0x7007, 0x60fe);
        Code(machine, 0x1010, 0x7205, 0x4e75);
        machine.Reset();
        using var debugger = machine.OpenDebugger();
        debugger.RecordTrace(16);
        debugger.Run(LightweightDebugCommand.StepInto);
        Assert.Equal(0x1002u, machine.Cpu.ProgramCounter);
        machine.WriteChipWordDma(0x1002, callInPipe ? (ushort)0x7203 : (ushort)0x610c);
        Assert.Equal(!callInPipe, debugger.Disassemble(0x1002)!.Value.IsCall);
        var outcome = debugger.Run(LightweightDebugCommand.StepOver, 32);
        Assert.Equal(LightweightDebugStop.Step, outcome);
        Assert.Equal(0x1004u, machine.Cpu.ProgramCounter);
        Assert.Equal(callInPipe ? 5u : 3u, machine.Cpu.D[1]);
        Assert.Equal(callInPipe ? 4 : 2, debugger.RecentInstructions().Length);
    }

    [Theory]
    [InlineData(M68kCpuModel.M68000)]
    [InlineData(M68kCpuModel.M68010)]
    [InlineData(M68kCpuModel.M68EC020)]
    [InlineData(M68kCpuModel.M68020)]
    [InlineData(M68kCpuModel.M68030)]
    [InlineData(M68kCpuModel.M68040)]
    [InlineData(M68kCpuModel.M68060)]
    [InlineData(M68kCpuModel.M68040, M68kExecutionMode.Jit)]
    public void StepOutStopsAtReturnToUserStackAfterANestedHandlerCall(M68kCpuModel model,
        M68kExecutionMode mode = M68kExecutionMode.Interpreter)
    {
        using var machine = new LightweightA500Machine(new() { CpuModel = model, CpuExecutionMode = mode });
        Code(machine, 0x80, 0, 0x1110);
        // Set USP, drop supervisor mode, TRAP #0, MOVEQ #5,D0.
        Code(machine, 0x1000, 0x207c, 3, 0, 0x4e60, 0x46fc, 0, 0x4e40, 0x7005, 0x60fe);
        Code(machine, 0x1110, 0x610e, 0x7407, 0x4e73);
        Code(machine, 0x1120, 0x7203, 0x4e75);
        machine.Reset();
        using var debugger = machine.OpenDebugger();
        debugger.SetBreakpoint(0x1110, true);
        Assert.Equal(LightweightDebugStop.Breakpoint, debugger.Run(LightweightDebugCommand.Continue, 64));
        Assert.Equal(0x1110u, machine.Cpu.ProgramCounter);
        Assert.NotEqual(0, machine.Cpu.StatusRegister & 0x2000);
        var stop = debugger.Run(LightweightDebugCommand.StepOut, 64);
        Assert.Equal(LightweightDebugStop.Step, stop);
        Assert.Equal(0x100eu, machine.Cpu.ProgramCounter);
        Assert.Equal(0, machine.Cpu.StatusRegister & 0x2000);
        Assert.Equal(0x30000u, machine.Cpu.A[7]);
        Assert.Equal(0u, machine.Cpu.D[0]);
        Assert.Equal(3u, machine.Cpu.D[1]);
        Assert.Equal(7u, machine.Cpu.D[2]);
    }

    [Fact]
    public void InspectorShowsCurrentBeamAndControllerReadbacksAndLeavesHardwareUntouched()
    {
        using var machine = new LightweightA500Machine();
        machine.SetPaddlePosition(0, 17, 80);
        machine.SetPaddlePosition(1, 0, 255);
        machine.SubmitInput(new(0, 8, 0, 17, -8, 0));
        Code(machine, 0xdff034, 1);
        machine.AdvanceHardwareTo(28 * LightweightClock.CpuCyclesPerLine);
        machine.Cpu.Cycles = machine.Cycle;
        using var debugger = machine.OpenDebugger();
        using var before = new MemoryStream();
        machine.SaveState(before);
        var view = debugger.InspectChipset();
        Assert.Equal(28, view.Read(6) >> 8);
        Assert.Equal(0xf811, view.Read(0x00a));
        Assert.Equal(0x0003, view.Read(0x00c));
        Assert.Equal(0x1411, view.Read(0x012));
        Assert.Equal(0x1400, view.Read(0x014));
        Assert.Equal(0x1100, view.Read(0x016) & 0x5500);
        foreach (var address in new uint[] { 4, 6, 10, 12, 0x12, 0x14, 0x16, 0x1a, 0x7c })
        {
            Assert.True(debugger.TryPeekWord(0xdff000 + address, out var value));
            Assert.Equal(view.Read((int)address), value);
        }
        using var after = new MemoryStream();
        machine.SaveState(after);
        Assert.Equal(before.ToArray(), after.ToArray());
    }

    [Fact]
    public void InterruptEntryCanBreakAtFirstHandlerInstruction()
    {
        using var machine = new LightweightA500Machine();
        Code(machine, 0x6c, 0, 0x1110);
        Code(machine, 0x1000, 0x33fc, 0xc020, 0xdf, 0xf09a, 0x33fc, 0x8020, 0xdf, 0xf09c,
            0x46fc, 0x2000, 0x4e71, 0x60fc);
        Code(machine, 0x1110, 0x7403, 0x33fc, 0x0020, 0xdf, 0xf09c, 0x4e73);
        machine.Reset();
        using var debugger = machine.OpenDebugger();
        debugger.SetBreakpoint(0x1110, true);
        Assert.Equal(LightweightDebugStop.Breakpoint, debugger.Run(LightweightDebugCommand.Continue, 1024));
        Assert.Equal(0x1110u, machine.Cpu.ProgramCounter);
        Assert.Equal(0u, machine.Cpu.D[2]);
        debugger.Run(LightweightDebugCommand.StepInto);
        Assert.Equal(3u, machine.Cpu.D[2]);
    }

    internal static void AssertInspectorReads(LightweightA500Machine machine, params (uint Address, int Value)[] cases)
    {
        static byte[] Checkpoint(LightweightA500Machine m)
        {
            using var state = new MemoryStream();
            m.SaveState(state);
            return state.ToArray();
        }
        using var debug = machine.OpenDebugger();
        var original = Checkpoint(machine);
        for (var pass = 0; pass < 2; pass++)
        {
            foreach (var (address, value) in cases)
            {
                Assert.True(debug.TryPeekWord(address, out var actual), $"Unavailable at ${address:X8}");
                Assert.Equal(value, actual);
            }
            _ = debug.InspectChipset();
            Assert.Equal(original, Checkpoint(machine));
        }
    }

    [Fact]
    public void InspectorReadsBothCiaLanesWithoutAcknowledgingAnInterruptOrLatchingTod()
    {
        using var machine = new LightweightA500Machine();
        long cycle = 0;
        void Write(uint address, byte value) => machine.WriteByte(address, value, ref cycle, M68kBusAccessKind.CpuDataWrite);
        Write(0xbfea01, 0x23);
        Write(0xbfe901, 0x45);
        Write(0xbfe801, 0x67);
        Write(0xbfd200, 0x3c);
        Write(0xbfe201, 0x83);
        Write(0xbfed01, 0x81);
        Write(0xbfe401, 12);
        Write(0xbfe501, 0);
        Write(0xbfee01, 0x19); // start, load, one-shot
        machine.AdvanceHardwareTo(cycle + 500);
        cycle = machine.Cpu.Cycles = machine.Cycle;
        AssertInspectorReads(machine, (0xbfea00, 0xff23), (0xbfe900, 0xff45), (0xbfe800, 0xff67),
            (0xbfe100, 0xffff), (0xbfd200, 0x3cff), (0xbfc200, 0x3c83), (0xbfed00, 0xff81));
        Assert.Equal(0x81, machine.ReadByte(0xbfed01, ref cycle, M68kBusAccessKind.CpuDataRead));
        Assert.Equal(0, machine.ReadByte(0xbfed01, ref cycle, M68kBusAccessKind.CpuDataRead));
    }

    [Fact]
    public void InspectorReadsAkikoWithoutCommittingPendingChunkyConversionOrConsumingPlanes()
    {
        using var machine = new LightweightA500Machine(LightweightA500Configuration.CreateCd32());
        long cycle = 0;
        var bus = new LightweightAcceleratorBus(machine, M68kCpuModel.M68EC020);
        for (var i = 0; i < 8; i++) bus.WriteLong(0xb80038, 0x01030103, ref cycle, M68kBusAccessKind.CpuDataWrite);
        machine.Cpu.Cycles = machine.Cycle;
        AssertInspectorReads(machine, (0xb80000, 0xc0ca), (0xb80002, 0xcafe), (0xb80038, 0xffff), (0xb8003a, 0xffff));
        Assert.Equal(0xffffffffu, bus.ReadLong(0xb80038, ref cycle, M68kBusAccessKind.CpuDataRead));
        machine.Cpu.Cycles = machine.Cycle;
        AssertInspectorReads(machine, (0xb80038, 0x5555), (0xb8003a, 0x5555));
        Assert.Equal(0x55555555u, bus.ReadLong(0xb80038, ref cycle, M68kBusAccessKind.CpuDataRead));
    }

    [Fact]
    public void CustomMirrorsFollowTheFittedMotherboardAndNeverMaskSlowRam()
    {
        using var machine = new LightweightA500Machine();
        Code(machine, 0xc00000, 0xbeef);
        Code(machine, 0xdff09a, 0x8123);
        machine.Cpu.Cycles = machine.Cycle;
        AssertInspectorReads(machine, (0xc00000, 0xbeef), (0xde101c, 0x0123), (0xdf001c, 0x0123));
        using var a600 = new LightweightA500Machine(LightweightA500Configuration.CreateA600());
        AssertInspectorReads(a600, (0xde1000, 0x8000), (0xde101c, 0), (0xda201c, 0xffff));
        long cycle = 0;
        int code = 0;
        for (int i = 0; i < 8; i++)
            code = (code << 1) | (a600.ReadByte(0xde1000, ref cycle, M68kBusAccessKind.CpuDataRead) >> 7);
        Assert.Equal(0xd1, code);
    }
}
