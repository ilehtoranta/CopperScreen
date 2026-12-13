using System.Buffers.Binary;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightCd32XaTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("CopperXa-");
    public void Dispose() => _root.Delete(true);

    private string Track(int width, params byte[][] sectors)
    {
        var path = Path.Combine(_root.FullName, "xa.cue");
        using var output = File.Create(Path.Combine(_root.FullName, "xa.bin"));
        foreach (var sector in sectors) output.Write(sector.AsSpan(2352 - width));
        File.WriteAllText(path, $"FILE \"xa.bin\" BINARY\n TRACK 01 MODE2/{width}\n INDEX 01 00:00:00\n");
        return path;
    }

    private static byte[] Sector(bool form2)
    {
        var sector = new byte[2352];
        sector.AsSpan(1, 10).Fill(0xff);
        sector[13] = sector[15] = 2;
        sector[16] = sector[20] = 1;
        sector[18] = sector[22] = form2 ? (byte)0x62 : (byte)8;
        var end = form2 ? 2348 : 2072;
        for (var i = 24; i < end; i++) sector[i] = (byte)(13 * i + 19);
        uint edc = 0;
        for (var i = 16; i < end; i++)
        {
            edc ^= sector[i];
            for (var bit = 0; bit < 8; bit++)
                edc = (edc & 1) != 0 ? 0xD8018001u ^ (edc >> 1) : edc >> 1;
        }
        BinaryPrimitives.WriteUInt32LittleEndian(sector.AsSpan(end), edc);
        return sector;
    }

    [Theory]
    [InlineData(2352, true)]
    [InlineData(2352, false)]
    [InlineData(2336, true)]
    [InlineData(2336, false)]
    public void Mode2PreservesBothFormsAndAllPayloadBytes(int width, bool form2)
    {
        var expected = Sector(form2);
        var path = Track(width, expected);
        using var disc = LightweightCd32DiscImage.Open(path);
        Assert.True(disc.GetTrack(0).Mode2);
        Assert.True(disc.IsData(0));
        Assert.False(disc.IsAudio(0));
        Assert.True(disc.Request(0));
        var actual = new byte[2352];
        Assert.True(disc.CopyRequestedSector(actual));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(2352)]
    [InlineData(2336)]
    public void MalformedSubheadersAndLaterBadChecksumsAreRejected(int width)
    {
        var bad = Sector(true);
        bad[21]++;
        var path = Track(width, bad);
        Assert.Throws<InvalidDataException>(() => LightweightCd32DiscImage.Open(path));
        var damaged = Sector(false);
        damaged[256]++;
        Track(width, Sector(false), damaged);
        using var disc = LightweightCd32DiscImage.Open(path);
        Assert.True(disc.Request(1));
        Assert.False(disc.CopyRequestedSector(new byte[2352]));
    }

    [Theory]
    [InlineData(2352)]
    [InlineData(2336)]
    public void OnlyFormTwoCanOmitItsErrorDetectionCode(int width)
    {
        var video = Sector(true);
        video.AsSpan(2348, 4).Clear();
        var data = Sector(false);
        data.AsSpan(2072, 4).Clear();
        using (var disc = LightweightCd32DiscImage.Open(Track(width, video, data)))
        {
            var raw = new byte[2352];
            Assert.True(disc.Request(0));
            Assert.True(disc.CopyRequestedSector(raw));
            Assert.Equal(video, raw);
            Assert.True(disc.Request(1));
            Assert.False(disc.CopyRequestedSector(raw));
        }
        var cue = Track(width, data);
        Assert.Throws<InvalidDataException>(() => LightweightCd32DiscImage.Open(cue));
    }

    [Fact]
    public void RawBinDetectsMode2AndCueCannotMislabelItAsMode1()
    {
        var path = Track(2352, Sector(true));
        using (var disc = LightweightCd32DiscImage.Open(Path.ChangeExtension(path, ".bin")))
            Assert.True(disc.GetTrack(0).Mode2);
        File.WriteAllText(path, File.ReadAllText(path).Replace("MODE2", "MODE1"));
        Assert.Throws<InvalidDataException>(() => LightweightCd32DiscImage.Open(path));
    }
}
