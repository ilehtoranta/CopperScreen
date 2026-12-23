using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Copper68k;
using CopperMod.Amiga.Lightweight;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class CopperGuiOwnershipTests
{
    [CopperStartTheory]
    [InlineData("CSBoot:1", 0, 0, true)]
    [InlineData("CSBoot:1", 1, 0, false)]
    [InlineData("CSBoot:1", 0, 1, false)]
    [InlineData(null, 0, 0, false)]
    [InlineData("", 0, 0, false)]
    [InlineData("CSBoot:2", 0, 0, false)]
    [InlineData("CSBoot:10", 0, 0, false)]
    [InlineData("Other", 0, 0, false)]
    public void FullDiskChecksOwnershipAndLifetime(string? id, int clients, int firstScreen, bool allowed)
    {
        using var disk = typeof(CopperScreenBundledCopperOs).Assembly
            .GetManifestResourceStream("CopperScreen.Bundled.CopperOS.hdf")!;
        using var buffer = new MemoryStream();
        disk.CopyTo(buffer);
        var gui = CopperScreenCopperOsSystemUpdate.ReadGui(buffer.ToArray());
        // Execute the actual relocation-free CopperGUI routine with its D0 ABI.
        const int entry = 0x4000, library = 0x6000, text = 0x7101, stack = 0x8000, done = 0x9000;
        var machine = new LightweightA500Machine(new() { CpuModel = M68kCpuModel.M68000 });
        machine.LoadKickstart(new byte[524288]);
        var clock = machine.Cycle;
        machine.WriteByte(0xBFE201, 1, ref clock, default);
        machine.WriteByte(0xBFE001, 0, ref clock, default);
        var ram = MemoryMarshal.AsMemory(machine.ChipRam).Span;
        gui.AsSpan(106962, 134).CopyTo(ram[entry..]);
        ram.Slice(library, 64).Clear();
        // The correct ID works without any private layout. A foreign library
        // matching the former 71-vector fingerprint must still be rejected.
        if (id == "Other")
        {
            BinaryPrimitives.WriteUInt32BigEndian(ram[(library + 10)..], library + 256);
            BinaryPrimitives.WriteUInt16BigEndian(ram[(library + 16)..], 426);
            BinaryPrimitives.WriteUInt16BigEndian(ram[(library + 18)..], 2066);
        }
        BinaryPrimitives.WriteUInt16BigEndian(ram[(library + 20)..], 33);
        BinaryPrimitives.WriteUInt16BigEndian(ram[(library + 32)..], (ushort)clients);
        BinaryPrimitives.WriteUInt32BigEndian(ram[(library + 60)..], (uint)firstScreen);
        if (id != null)
        {
            Encoding.ASCII.GetBytes(id + "\0").CopyTo(ram[text..]);
            BinaryPrimitives.WriteUInt32BigEndian(ram[(library + 24)..], text);
        }
        BinaryPrimitives.WriteUInt32BigEndian(ram[stack..], done);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var core = (IM68kCore)machine.GetType().GetField("_cpu", flags)!.GetValue(machine)!;
        var advance = machine.GetType().GetMethod("AdvanceHardwareTo", flags)!.CreateDelegate<Action<long>>(machine);
        core.Reset(entry, stack);
        machine.Cpu.Cycles = machine.Cycle;
        machine.Cpu.D[0] = library;
        for (var i = 0; i < 100 && machine.Cpu.ProgramCounter != done; i++)
        {
            core.ExecuteInstruction();
            advance(machine.Cpu.Cycles);
        }
        Assert.Equal((uint)done, machine.Cpu.ProgramCounter);
        Assert.Equal(allowed ? 1u : 0u, machine.Cpu.D[0]);
    }
}
