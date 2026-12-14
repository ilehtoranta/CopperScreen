using System.Buffers.Binary;
using System.IO.Compression;

namespace CopperScreen.Tests;

public sealed class RomIdentityTests
{
    [Fact]
    public void SameRevisionCanTargetDifferentMachines()
    {
        const string a1200 = "6d43840d4099a74170ea0f0425b6257c3891ebcaa39c4d1840075a9ab22b5707";
        const string a4000 = "a591a46f69d02875e4ff6e8efe8c7e90b63e3ca41ca7cf5715bf7b3b9a25e241";
        var first = CopperScreenRomIdentity.IdentifyDigest("a4000.rom", a1200)!;
        var second = CopperScreenRomIdentity.IdentifyDigest("a1200.rom", a4000)!;
        Assert.Equal((first.Major, first.Revision), (second.Major, second.Revision));
        Assert.True(first.Fits(CopperScreenMachineModel.Amiga1200));
        Assert.False(first.Fits(CopperScreenMachineModel.Amiga500));
        Assert.False(second.Fits(CopperScreenMachineModel.Amiga1200));
        Assert.Null(CopperScreenRomIdentity.IdentifyDigest("a1200.rom", new string('0', 64)));
    }

    internal static byte[] Firmware(bool full)
    {
        var bytes = new byte[full ? 1048576 : 524288];
        var header = bytes.AsSpan(bytes.Length - 524288 + 8);
        (full ? "CSFL"u8 : "CSMI"u8).CopyTo(header);
        header[4] = 0x12;
        header[5] = 37;
        BinaryPrimitives.WriteUInt16BigEndian(header[6..], 366);
        return bytes;
    }

    [Theory]
    [InlineData(true, "Full")]
    [InlineData(false, "Mini")]
    public void ReadsResetBankWithoutDependingOnPayload(bool full, string product)
    {
        var bytes = Firmware(full);
        var entry = CopperScreenRomLibrary.Identify("kick13.rom", bytes);
        Assert.Equal($"CopperStart {product} 2.37 · 2021-01-01", entry.Identity);
        Assert.True(entry.Fits(CopperScreenMachineModel.Amiga1200));
        Assert.False(entry.Fits(CopperScreenMachineModel.Amiga600));
        bytes[^100] ^= 0x55;
        Assert.Equal(entry, CopperScreenRomLibrary.Identify("kick13.rom", bytes));
        if (full)
            Assert.Throws<NotSupportedException>(() => CopperScreenKickstartRomArchive.IdentifyNativeVersion(bytes));
        else
            Assert.Equal(KickstartVersion.CopperStartMini, CopperScreenKickstartRomArchive.IdentifyNativeVersion(bytes));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DailyBuildReopensWithSelectedMachine(bool full)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.rom");
        try
        {
            var bytes = Firmware(full);
            File.WriteAllBytes(path, bytes);
            var options = CopperScreenStartupOptions.Parse(["--rom", path], AppContext.BaseDirectory);
            Assert.Null(options.Error);
            Assert.True(options.Profile.ExternalCopperStart);
            Assert.Equal(full ? KickstartVersion.CopperStartFull : KickstartVersion.CopperStartMini, options.Profile.KickstartVersion);
            Assert.Equal(full ? 2097152 : 524288, options.Profile.ChipRamSize);
            Assert.Equal(full ? M68kBackendKind.AccurateM68EC020 : M68kBackendKind.AccurateM68000, options.Profile.CpuBackend);
            Assert.Null(CopperScreenLightweightSession.GetValidationError(options));
            bytes[^100] ^= 0x55;
            bytes[bytes.Length - 524288 + 15]++;
            File.WriteAllBytes(path, bytes);
            Assert.False(CopperScreenCopperStartRom.IsQualifiedFull(bytes));
            Assert.Equal(full, CopperScreenCopperStartRom.RequiresClearedChipRam(bytes));
            using var session = new CopperScreenLightweightSession(options);
            Assert.Contains("2021-01-02", session.ProfileName);
            File.WriteAllBytes(path, Firmware(!full));
            Assert.Throws<NotSupportedException>(() => new CopperScreenLightweightSession(options));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void UnknownFormatsAndWrongBanksAreNotMini()
    {
        var bytes = Firmware(false);
        bytes[12] = 0x20;
        Assert.Throws<NotSupportedException>(() => CopperScreenRomLibrary.Identify("", bytes));
        "CSMI\0\u0001\0\0"u8.CopyTo(bytes.AsSpan(8));
        Assert.Equal("CopperStart Mini (legacy)", CopperScreenRomLibrary.Identify("", bytes).Identity);
        var pair = new byte[1048576];
        bytes.CopyTo(pair, 0);
        Assert.Null(CopperScreenRomIdentity.IdentifyFirmware("", pair));
    }

    [Fact]
    public void UnknownDumpRequiresValidCarryChecksumForIndexing()
    {
        var bytes = new byte[524288];
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(12), 0x00280044);
        Assert.Throws<InvalidDataException>(() => CopperScreenRomLibrary.Identify("", bytes));
        BinaryPrimitives.WriteUInt32BigEndian(bytes, ~0x00280044u);
        var entry = CopperScreenRomLibrary.Identify("", bytes);
        Assert.False(entry.KnownDump);
        Assert.Equal(KickstartVersion.Kickstart31, entry.Version);
    }

    [Theory]
    [InlineData((int)CopperScreenMachineModel.Amiga500, (int)CopperScreenMachineModel.Amiga500)]
    [InlineData((int)CopperScreenMachineModel.Amiga500Ecs, (int)CopperScreenMachineModel.Amiga500Ecs)]
    [InlineData((int)CopperScreenMachineModel.Amiga1200, (int)CopperScreenMachineModel.Amiga1200)]
    [InlineData((int)CopperScreenMachineModel.Amiga600, (int)CopperScreenMachineModel.Amiga500)]
    public void MiniSelectsCompatiblePreset(int initial, int expected)
    {
        var current = CopperScreenMachinePresets.Apply(new(), (CopperScreenMachineModel)initial);
        var image = CopperScreenRomLibrary.Identify("daily.rom", Firmware(false));
        var selected = CopperScreenLaunchWorkflow.SelectCopperStart(current, image);
        Assert.Equal((CopperScreenMachineModel)expected, CopperScreenMachinePresets.Identify(selected));
        Assert.Null(CopperScreenAvailability.GetUnavailableReason(selected, AppContext.BaseDirectory));
    }

    [Fact]
    public void ArchiveUsesMiniIdentityBeforeMisleadingNames()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.zip");
        try
        {
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                using (var stream = zip.CreateEntry("CopperStart-Mini.rom").Open()) stream.Write(new byte[524288]);
                using (var stream = zip.CreateEntry("other.bin").Open()) stream.Write(Firmware(false));
            }
            Assert.Equal(Firmware(false), CopperScreenKickstartRomArchive.ReadNativeRom(path, KickstartVersion.CopperStartMini));
        }
        finally { File.Delete(path); }
    }
}
