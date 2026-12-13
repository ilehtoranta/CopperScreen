using CopperDisk;
using Copper68k;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightStorageTimingTests
{
    private sealed class SectorObserver : ILightweightStorageObserver
    {
        internal ulong LastSector;
        internal int Fetches;
        public void ReadCommand(bool ide, ulong sector, uint bytes, long cycle) { }
        public void MediaRead(ulong sector, long cycle) { LastSector = sector; Fetches++; }
        public void PioRead(int bytes, long cycle) { }
        public void Completed(bool ide, long cycle) { }
    }

    [Fact]
    public void ReturningToCachedDataRedirectsPrefetchAndSkipsProtectedCachedSuccessors()
    {
        using var media = new Media(); using var backing = AmigaHardfile.Open(media.Configuration);
        var observer = new SectorObserver();
        var drive = new LightweightStorageDrive(backing, LightweightDriveTimingProfile.Hdd with { ReadAheadBytes = 2048 }, observer);
        Span<byte> bytes = stackalloc byte[512];
        drive.Request(10, 0); var cycle = drive.NextCycle; drive.Step(cycle); drive.CopySector(bytes);
        while (drive.NextCycle != long.MaxValue) { cycle = drive.NextCycle; drive.Step(cycle); }
        drive.Request(1000, cycle); cycle = drive.NextCycle; drive.Step(cycle); drive.CopySector(bytes);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        drive.Request(12, cycle); var ready = drive.Ready; drive.CopySector(bytes);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Assert.Equal(0, allocated); Assert.True(ready); Assert.Equal(12, bytes[0]);
        var next = drive.NextCycle; Assert.NotEqual(long.MaxValue, next);
        var fetches = observer.Fetches; drive.Step(next - 1); Assert.Equal(fetches, observer.Fetches);
        drive.Step(next); Assert.Equal(15u, observer.LastSector);
        foreach (var sector in new ulong[] { 13, 14 })
        { drive.Request(sector, next); Assert.True(drive.Ready); drive.CopySector(bytes); Assert.Equal((byte)sector, bytes[0]); }
    }
    [Theory]
    [InlineData(1048576)]
    [InlineData(2097152)]
    public void A600GayleProbeDoesNotWriteCustomInterruptEnable(int chipBytes)
    {
        using var machine = new LightweightA500Machine(LightweightA500Configuration.CreateA600(chipBytes));
        long cycle = 0;
        const M68kBusAccessKind write = M68kBusAccessKind.CpuDataWrite, read = M68kBusAccessKind.CpuDataRead;
        // The native 37.350 scsi.device probes the Gary mirror before reading Gayle ID.
        machine.WriteWord(0xde109a, 0xbfff, ref cycle, write);
        Assert.Equal(0, machine.ReadWord(0xdff01c, ref cycle, read));
        machine.WriteByte(0xde1000, 0, ref cycle, write);
        var id = 0;
        for (var i = 0; i < 8; i++) id = (id << 1) | (machine.ReadByte(0xde1000, ref cycle, read) >> 7);
        Assert.Equal(0xd1, id);
        Assert.Equal(0xffff, machine.ReadWord(0x600000, ref cycle, read));
        Assert.Equal(0xff, machine.ReadByte(0xda201c, ref cycle, read));
        Assert.Equal(0, machine.ReadByte(0xda8000, ref cycle, read));
        Assert.True(machine.IsA600);
        Assert.Throws<ArgumentException>(() => new LightweightA500Machine(
            LightweightA500Configuration.CreateA600() with { CpuModel = M68kCpuModel.M68020 }));
        using var plus = new LightweightA500Machine(LightweightA500Configuration.CreateA600(chipBytes) with { A600 = false });
        cycle = 0;
        plus.WriteWord(0xde109a, 0xbfff, ref cycle, write);
        Assert.Equal(0x3fff, plus.ReadWord(0xdff01c, ref cycle, read));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void NativeIdeRoundTripsLastTwoSectorsAndRaisesCompletionIrq(bool a1200, bool cf)
    {
        using var media = new Media();
        var ide = new LightweightIdeDriveConfiguration(new(0, media.Path, readOnly: false) { ExposeBootNode = false })
            { Timing = cf ? LightweightDriveTimingProfile.Cf : LightweightDriveTimingProfile.Hdd };
        var config = a1200 ? new LightweightA500Configuration
        {
            AgnusModel = LightweightAgnusModel.Mos8374Alice, DeniseModel = LightweightDeniseModel.Lisa4203,
            CpuModel = M68kCpuModel.M68EC020, ChipRamBytes = 2097152, SlowRamBytes = 0, IdeMaster = ide
        } : LightweightA500Configuration.CreateA600(ideMaster: ide);
        long cycle = 0;
        using (var machine = new LightweightA500Machine(config))
        {
            const M68kBusAccessKind read = M68kBusAccessKind.CpuDataRead, write = M68kBusAccessKind.CpuDataWrite;
            byte R(uint address) => machine.ReadByte(address, ref cycle, read);
            void W(uint address, byte value) => machine.WriteByte(address, value, ref cycle, write);
            void Wait()
            {
                for (var i = 0; i < 16 && (R(0xda3018) & 0x80) != 0; i++)
                {
                    Assert.NotEqual(long.MaxValue, machine.NextStorageCycle);
                    machine.AdvanceHardwareTo(machine.NextStorageCycle);
                }
            }
            W(0xdaa000, 0x80);
            W(0xda2018, 0xe0); W(0xda2008, 2); W(0xda200c, 0xfe); W(0xda2010, 7); W(0xda2014, 0);
            W(0xda201c, 0x30);
            Wait();
            Assert.Equal(0x58, R(0xda3018));
            Assert.Equal(0, R(0xda9000));
            for (var sector = 0; sector < 2; sector++)
            {
                for (var word = 0; word < 256; word++)
                    machine.WriteWord(0xda2000, (ushort)(0x4100 + sector * 256 + word), ref cycle, write);
                Wait();
                Assert.Equal(0x80, R(0xda9000));
                Assert.Equal(sector == 0 ? 0x58 : 0x50, R(0xda201c));
                Assert.Equal(1 - sector, R(0xda2008));
                W(0xda9000, 0x7c);
                Assert.Equal(0, R(0xda9000));
            }
            W(0xda201c, 0xe7); Wait(); Assert.Equal(0x50, R(0xda201c));
            W(0xda2008, 2); W(0xda200c, 0xff); W(0xda201c, 0x30); Wait();
            Assert.Equal(0x51, R(0xda201c)); Assert.Equal(0x10, R(0xda2004));
        }
        var image = File.ReadAllBytes(media.Path);
        for (var i = 0; i < 512; i++)
            Assert.Equal(0x4100 + i, System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(image.AsSpan(image.Length - 1024 + i * 2)));
    }

    [Fact]
    public void WriteMultipleInvalidatesReadAheadAndResetDiscardsPartialPio()
    {
        using var media = new Media();
        var original = File.ReadAllBytes(media.Path);
        using var ata = new LightweightAtaDrive(new(new(0, media.Path, false) { ExposeBootNode = false })
            { Timing = LightweightDriveTimingProfile.Hdd with { ReadAheadBytes = 2048 } }, null);
        long cycle = 0;
        void Issue(byte command, byte count)
        {
            ata.WriteRegister(6, 0xe0, cycle);
            ata.WriteRegister(2, count, cycle);
            ata.WriteRegister(3, 10, cycle);
            ata.WriteRegister(7, command, cycle);
            Settle();
        }
        void Settle()
        {
            for (var i = 0; i < 20 && ata.NextCycle != long.MaxValue; i++)
            {
                cycle = ata.NextCycle;
                ata.Step(cycle);
            }
        }
        Issue(0x20, 1);
        for (var i = 0; i < 256; i++) _ = ata.ReadData(++cycle, true);
        Issue(0xc6, 2);
        Issue(0xc5, 2);
        for (var i = 0; i < 400; i++) ata.WriteData((ushort)i, ++cycle);
        ata.WriteControl(4, ++cycle); ata.WriteControl(0, ++cycle); Settle();
        ata.Flush();
        using (var stream = new FileStream(media.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            var current = new byte[original.Length];
            stream.ReadExactly(current);
            Assert.Equal(original, current);
        }
        Issue(0xc5, 2);
        Assert.Equal(0x58, ata.ReadRegister(7, true, false));
        for (var i = 0; i < 512; i++) ata.WriteData((ushort)(0x8000 + i), ++cycle);
        Settle();
        Assert.Equal(0x50, ata.ReadRegister(7, false, true));
        Issue(0xc4, 2);
        for (var i = 0; i < 512; i++) Assert.Equal(0x8000 + i, ata.ReadData(++cycle, true));
    }

    private sealed class Media : IDisposable
    {
        internal readonly string Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "copper-storage-" + Guid.NewGuid().ToString("N") + ".hdf");
        internal AmigaHardfileConfiguration Configuration => new(0, Path, readOnly: true) { ExposeBootNode = false };
        internal Media()
        {
            var bytes = new byte[1024 * 1024];
            for (var sector = 0; sector < bytes.Length / 512; sector++) bytes.AsSpan(sector * 512, 512).Fill((byte)sector);
            File.WriteAllBytes(Path, bytes);
        }
        public void Dispose() => File.Delete(Path);
    }

    [Fact]
    public void RotationalEdgesDoNotLoseATurnWhenRoundedToMachineCycles()
    {
        using var media = new Media(); using var backing = AmigaHardfile.Open(media.Configuration);
        var drive = new LightweightStorageDrive(backing, LightweightDriveTimingProfile.Hdd with
        { Heads = 1, SectorsPerTrack = 4, RevolutionsPerMinute = 60, TrackSkewSectors = 0 }, null);
        drive.Request(0, 0); Assert.False(drive.Ready);
        Assert.Equal((LightweightStorageDrive.ClockHz + 3) / 4, drive.NextCycle);
        var first = drive.NextCycle; drive.Step(first);
        Span<byte> data = stackalloc byte[512]; drive.CopySector(data); Assert.Equal(0, data[0]);
        drive.Request(1, first);
        Assert.Equal((LightweightStorageDrive.ClockHz + 1) / 2, drive.NextCycle);
        drive.Step(drive.NextCycle); drive.CopySector(data); Assert.Equal(1, data[0]);
    }

    [Fact]
    public void BackgroundReadAheadStopsAtCapacityAndProtectsTheRequestedSector()
    {
        using var media = new Media(); using var backing = AmigaHardfile.Open(media.Configuration);
        var drive = new LightweightStorageDrive(backing, LightweightDriveTimingProfile.Hdd with { ReadAheadBytes = 2048 }, null);
        drive.Request(20, 0); drive.Step(drive.NextCycle);
        var events = 0; long cycle = 0;
        while (drive.NextCycle != long.MaxValue && events++ < 20) { cycle = drive.NextCycle; drive.Step(cycle); }
        Assert.True(events <= 5); Assert.Equal(long.MaxValue, drive.NextCycle);
        Span<byte> data = stackalloc byte[512]; drive.CopySector(data); Assert.Equal(20, data[0]);
        drive.Request(21, cycle); Assert.True(drive.Ready); drive.CopySector(data); Assert.Equal(21, data[0]);
        Assert.NotEqual(long.MaxValue, drive.NextCycle);
    }

    [Fact]
    public void RedirectedStreamCanUseTheEntireReadAheadCache()
    {
        using var media=new Media(); using var backing=AmigaHardfile.Open(media.Configuration);
        var drive=new LightweightStorageDrive(backing,LightweightDriveTimingProfile.Hdd with { ReadAheadBytes=2048 },null);
        Span<byte> data=stackalloc byte[512]; long cycle=0;
        drive.Request(0,cycle); cycle=drive.NextCycle; drive.Step(cycle); drive.CopySector(data);
        while(drive.NextCycle!=long.MaxValue) { cycle=drive.NextCycle; drive.Step(cycle); }
        drive.Request(1000,cycle); cycle=drive.NextCycle; drive.Step(cycle);
        var prefetched=0;
        while(drive.NextCycle!=long.MaxValue && prefetched<8)
        { cycle=drive.NextCycle; drive.Step(cycle); prefetched++; }
        Assert.Equal(4,prefetched);
        // Speculative replacement cannot overwrite the unread foreground sector.
        drive.CopySector(data); Assert.Equal(unchecked((byte)1000),data[0]);
        for(ulong sector=1001;sector<=1004;sector++)
        { drive.Request(sector,cycle); Assert.True(drive.Ready); drive.CopySector(data); Assert.Equal((byte)sector,data[0]); }
    }

    [Fact]
    public void SolidStateMediaHasNoMechanicalDelayOrSteadyStateAllocations()
    {
        using var media = new Media(); using var backing = AmigaHardfile.Open(media.Configuration);
        var drive = new LightweightStorageDrive(backing, LightweightDriveTimingProfile.Cf, null);
        Span<byte> data = stackalloc byte[512]; long cycle = 0;
        for (var i = 0; i < 20; i++) { drive.Request((uint)i, cycle); Assert.True(drive.Ready); drive.CopySector(data); }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++) { drive.Request((uint)(i * 17 % 1024), cycle); drive.CopySector(data); }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(0, cycle); Assert.Equal(long.MaxValue,drive.NextCycle);
    }

    [Theory]
    [InlineData(0x20)] [InlineData(0xC4)]
    public void AtaPioReadsRealSectorsAndOnlyDataStrobesConsumeThem(int command)
    {
        using var media = new Media(); using var ata = new LightweightAtaDrive(new(media.Configuration) { Timing = LightweightDriveTimingProfile.Cf }, null);
        long cycle = 0;
        void Ready() { for (var i = 0; i < 100 && (ata.ReadRegister(7, true, false) & 0x80) != 0; i++) { cycle = ata.NextCycle; ata.Step(cycle); } }
        ata.WriteRegister(6, 0xE0, cycle); ata.WriteRegister(2, 2, cycle); ata.WriteRegister(3, 7, cycle);
        ata.WriteRegister(7, (byte)command, cycle); Ready();
        Assert.True(ata.InterruptAsserted); Assert.Equal(0x58, ata.ReadRegister(7, true, false));
        Assert.True(ata.InterruptAsserted); ata.ReadRegister(7, false, true); Assert.False(ata.InterruptAsserted);
        for (var sector = 7; sector <= 8; sector++)
        {
            Assert.Equal((ushort)(sector * 0x101), ata.ReadData(cycle, false));
            for (var word = 0; word < 256; word++) Assert.Equal((ushort)(sector * 0x101), ata.ReadData(cycle++, true));
            Ready();
        }
        Assert.Equal(0x50, ata.ReadRegister(7, true, false)); Assert.Equal(0xFFFF, ata.ReadData(cycle, true));
    }

    [Fact]
    public void AtaErrorsResetSlaveAndInterruptMaskAreObservable()
    {
        using var media = new Media(); using var ata = new LightweightAtaDrive(new(media.Configuration) { Timing = LightweightDriveTimingProfile.Cf }, null);
        ata.WriteControl(2, 0); ata.WriteRegister(7, 0x30, 0); ata.Step(ata.NextCycle);
        Assert.Equal(0x51, ata.ReadRegister(7, true, false)); Assert.Equal(4, ata.ReadRegister(1, false, false)); Assert.False(ata.InterruptAsserted);
        ata.WriteControl(0, 1000); Assert.True(ata.InterruptAsserted);
        ata.WriteControl(4, 2000); Assert.Equal(0x80, ata.ReadRegister(7, true, false));
        ata.WriteControl(0, 2010); ata.Step(ata.NextCycle); Assert.Equal(0x50, ata.ReadRegister(7, true, false));
        ata.WriteRegister(6, 0xB0, 3000); Assert.Equal(0xFF, ata.ReadRegister(7, false, true));
    }

    [Theory]
    [InlineData(0xDA0000u)]
    [InlineData(0xDB0000u)]
    public void GayleIgnoresA5AndA13ButDecodesHigherRegisterBitsOnLongwordAccesses(uint bank)
    {
        using var media = new Media();
        using var machine = new LightweightA500Machine(new()
        {
            AgnusModel = LightweightAgnusModel.Mos8374Alice, DeniseModel = LightweightDeniseModel.Lisa4203,
            CpuModel = M68kCpuModel.M68EC020, ChipRamBytes = 2097152, SlowRamBytes = 0,
            IdeMaster = new(media.Configuration) { Timing = LightweightDriveTimingProfile.Cf }
        });
        long cycle = 20;
        const M68kBusAccessKind read = M68kBusAccessKind.CpuDataRead, write = M68kBusAccessKind.CpuDataWrite;
        machine.WriteLong(bank + 0x205C, 0xEC000000, ref cycle, write);
        machine.AdvanceHardwareTo(cycle + 1000);
        Assert.Equal(0x50, machine.ReadByte(0xDA201C, ref cycle, read));
        machine.WriteLong(bank + 0x203C, 0xEC000000, ref cycle, write); // IDENTIFY at the A5 mirror
        machine.AdvanceHardwareTo(cycle + 1000);
        Assert.Equal(0x58, machine.ReadByte(0xDA201C, ref cycle, read));
        Assert.Equal(0u, machine.ReadLong(bank + 0x2040, ref cycle, read));
        Assert.Equal(0x40000800u, machine.ReadLong(bank + 0x0020, ref cycle, read));
        Assert.Equal(0x00000400u, machine.ReadLong(0xDA2000, ref cycle, read));
    }

    [Fact]
    public void IdentifyUsesAtaByteOrderAndGayleFastRegistersAcknowledgeIrq()
    {
        using var media = new Media(); using var io = new LightweightA1200Io();
        io.Attach(new(media.Configuration) { Timing = LightweightDriveTimingProfile.Cf }, null);
        io.WriteByte(0xDAA000,0x80);
        io.WriteByte(0xDA2018, 0xA0); io.WriteByte(0xDA201C, 0xEC);
        Assert.Equal(0x80, io.ReadByte(0xDA2000)); // BSY before IDENTIFY is ready
        io.Step(io.NextCycle);
        Assert.Equal(0x80, io.ReadByte(0xDA9000));
        Assert.Equal(0x58, io.ReadByte(0xDA3018)); Assert.True(io.InterruptAsserted);
        // Wrong byte lane is floating and cannot acknowledge ATA INTRQ.
        Assert.Equal(0xFF, io.ReadByte(0xDA201D)); Assert.True(io.InterruptAsserted);
        Assert.Equal(0x58, io.ReadByte(0xDA201C)); Assert.True(io.InterruptAsserted);
        Assert.Equal(0,io.ReadByte(0xDA8000)); // live ATA line is now low
        io.WriteByte(0xDA9000,0x7C); Assert.False(io.InterruptAsserted);
        Assert.Equal(0xFF,io.ReadByte(0xDA401C)); // neither chip select
        Assert.Equal(0, io.ReadByte(0xDA2000));
        Assert.Equal(0, io.ReadByte(0xDA2001));
        Assert.Equal(0x4000, io.ReadWord(0xDA2000, 1000));
        Assert.Equal(0x0800, io.ReadWord(0xDA2000, 1000)); // eight cylinders
        io.ReadWord(0xDA2000, 1000);
        Assert.Equal(0x0400, io.ReadWord(0xDA2000, 1000));
        io.ReadWord(0xDA2000, 1000); io.ReadWord(0xDA2000, 1000);
        Assert.Equal(0x4000, io.ReadWord(0xDA2000, 1000));
        io.WriteByte(0xDA3018, 4, 1000); io.WriteByte(0xDA3018, 0, 1010); io.Step(io.NextCycle);
        io.WriteByte(0xDA000E, 3, 2000); // slow-bank sector-number lane
        Assert.Equal(3, io.ReadByte(0xDA200C));
        io.WriteByte(0xDAA000,0); io.WriteByte(0xDA201C,0xEC,3000); io.Step(io.NextCycle);
        Assert.False(io.InterruptAsserted); Assert.Equal(0x80,io.ReadByte(0xDA9000));
        io.WriteByte(0xDAA000,0x80); Assert.True(io.InterruptAsserted);
        io.WriteByte(0xDA9000,0x7C); Assert.False(io.InterruptAsserted);
        io.ReadByte(0xDA3018); Assert.False(io.InterruptAsserted); // ack before ATA status also works
        io.ReadByte(0xDA201C); Assert.False(io.InterruptAsserted);
    }

    [Fact]
    public void ChsReadMultipleDrainsEverySectorAndRejectsOutOfRange()
    {
        using var media = new Media(); using var ata = new LightweightAtaDrive(new(media.Configuration) { Timing = LightweightDriveTimingProfile.Cf }, null);
        long cycle = 0;
        void Ready() { while ((ata.ReadRegister(7, true, false) & 0x80) != 0) { cycle=ata.NextCycle; ata.Step(cycle); } }
        ata.WriteRegister(2,4,cycle); ata.WriteRegister(7,0xC6,cycle); Ready();
        ata.WriteRegister(6,0xA1,cycle); ata.WriteRegister(3,64,cycle); ata.WriteRegister(2,5,cycle); ata.WriteRegister(7,0xC4,cycle); Ready();
        // Cylinder 0, head 1, sector 64 is LBA 127; block crosses a track.
        for (var sector=127;sector<132;sector++)
        {
            for (var word=0;word<256;word++) Assert.Equal((ushort)(sector*0x101),ata.ReadData(cycle++,true));
            if (sector==130) { Assert.Equal(0x80,ata.ReadRegister(7,true,false)); Ready(); }
        }
        Assert.Equal(0x50,ata.ReadRegister(7,true,false)); Assert.Equal(0,ata.ReadRegister(2,false,false));
        ata.WriteRegister(3,0,cycle); ata.WriteRegister(2,1,cycle); ata.WriteRegister(7,0x20,cycle); Ready();
        Assert.Equal(0x51,ata.ReadRegister(7,true,false)); Assert.Equal(0x10,ata.ReadRegister(1,false,false));
    }

    [Fact]
    public void RandomRedirectCancelsPrefetchWithoutPublishingItsSector()
    {
        using var media = new Media(); using var backing = AmigaHardfile.Open(media.Configuration);
        var drive=new LightweightStorageDrive(backing,LightweightDriveTimingProfile.Hdd,null);
        Span<byte> data=stackalloc byte[512];
        drive.Request(10,0); var first=drive.NextCycle; drive.Step(first); drive.CopySector(data);
        var adjacent=drive.NextCycle;
        drive.Request(1600,first); var random=drive.NextCycle;
        Assert.True(random>adjacent);
        drive.CancelForeground(first+1); drive.Reset();
        Assert.False(drive.Ready); Assert.Equal(long.MaxValue,drive.NextCycle);
        drive.Request(10,0); Assert.Equal(first,drive.NextCycle);
    }

    [Fact]
    public void AtaCommandAndPioSteadyStateAllocateNothing()
    {
        using var media=new Media(); using var ata=new LightweightAtaDrive(new(media.Configuration) { Timing=LightweightDriveTimingProfile.Cf },null);
        long cycle=0; uint checksum=0;
        void Read(int sector)
        {
            ata.WriteRegister(6,0xE0,cycle); ata.WriteRegister(2,1,cycle); ata.WriteRegister(3,(byte)sector,cycle);
            ata.WriteRegister(7,0x20,cycle);
            while((ata.ReadRegister(7,true,false)&0x80)!=0) { cycle=ata.NextCycle; ata.Step(cycle); }
            ata.ReadRegister(7,false,true);
            for(var word=0;word<256;word++) checksum+=ata.ReadData(cycle++,true);
        }
        for(var i=0;i<20;i++) Read(i);
        var allocated=GC.GetAllocatedBytesForCurrentThread();
        for(var i=20;i<120;i++) Read(i);
        Assert.Equal(0,GC.GetAllocatedBytesForCurrentThread()-allocated); Assert.NotEqual(0u,checksum);
    }

    [Fact]
    public void MechanicalSeekCacheAndPrefetchSteadyStateAllocateNothing()
    {
        using var media=new Media(); using var backing=AmigaHardfile.Open(media.Configuration);
        var drive=new LightweightStorageDrive(backing,LightweightDriveTimingProfile.Hdd,null);
        var data=new byte[512]; long cycle=0;
        void Read(int index)
        {
            drive.Request((uint)(index*71%2048),cycle);
            while(!drive.Ready) { cycle=drive.NextCycle; drive.Step(cycle); }
            drive.CopySector(data);
        }
        for(var i=0;i<20;i++) Read(i);
        var allocated=GC.GetAllocatedBytesForCurrentThread();
        for(var i=20;i<120;i++) Read(i);
        Assert.Equal(0,GC.GetAllocatedBytesForCurrentThread()-allocated);
    }

    [Fact]
    public void AtaZeroSectorCountMeans256AndAdvancesTheTaskFile()
    {
        using var media=new Media(); using var ata=new LightweightAtaDrive(new(media.Configuration) { Timing=LightweightDriveTimingProfile.Cf },null);
        long cycle=0; ata.WriteRegister(6,0xE0,cycle); ata.WriteRegister(2,0,cycle); ata.WriteRegister(3,1,cycle); ata.WriteRegister(7,0x20,cycle);
        for(var sector=1;sector<=256;sector++)
        {
            while((ata.ReadRegister(7,true,false)&0x80)!=0) { cycle=ata.NextCycle; ata.Step(cycle); }
            Assert.Equal(0x58,ata.ReadRegister(7,false,true));
            for(var word=0;word<256;word++) Assert.Equal((ushort)((byte)sector*0x101),ata.ReadData(cycle++,true));
        }
        Assert.Equal(0x50,ata.ReadRegister(7,true,false)); Assert.Equal(0,ata.ReadRegister(2,false,false));
        Assert.Equal(1,ata.ReadRegister(3,false,false)); Assert.Equal(1,ata.ReadRegister(4,false,false));
    }

    [Fact]
    public void DebuggerDoesNotAcknowledgeIdeDriveOrConsumeAnIdentifyWord()
    {
        using var media = new Media();
        var ide = new LightweightIdeDriveConfiguration(new(0, media.Path, readOnly: true) { ExposeBootNode = false });
        using var m = new LightweightA500Machine(LightweightA500Configuration.CreateA600(ideMaster: ide));
        var cycle = m.Cycle;
        m.WriteByte(0xda201c, 0xec, ref cycle, M68kBusAccessKind.CpuDataWrite);
        m.AdvanceHardwareTo(m.NextStorageCycle);
        cycle = m.Cpu.Cycles = m.Cycle;
        LightweightDebuggerTests.AssertInspectorReads(m, (0xda8000, 0x8000), (0xda201c, 0x58ff), (0xda2000, 0x4000));
        using var debug = m.OpenDebugger();
        var board = debug.InspectChipset().Gayle!.Value;
        Assert.Equal(0x80, board.CardStatus);
        Assert.True(board.Drive is { ReadOnly: true, Interrupt: true, Command: 0xec, Status: 0x58, PioOffset: 0, PioLength: 512 });
        Assert.Equal(0x80, m.ReadByte(0xda8000, ref cycle, M68kBusAccessKind.CpuDataRead));
        Assert.Equal(0x58, m.ReadByte(0xda201c, ref cycle, M68kBusAccessKind.CpuDataRead));
        Assert.Equal(0x4000, m.ReadWord(0xda2000, ref cycle, M68kBusAccessKind.CpuDataRead));
        Assert.True(debug.InspectChipset().Gayle?.Drive is { Interrupt: false, PioOffset: 2 });
    }
}
