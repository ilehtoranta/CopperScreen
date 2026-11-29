using System;
using System.Linq;

namespace CopperDisk;

/// <summary>
/// Expert API for encoding decoded AmigaDOS sectors into canonical MFM track bytes.
/// </summary>
/// <remarks>
/// This helper generates standard AmigaDOS sector tracks. It is intended for emulators and disk tools that need
/// raw floppy-controller input rather than a filesystem-level view.
/// </remarks>
public static class AmigaDosTrackEncoder
{
    private const int EncodedSectorBytes = 0x440;
    private const int EncodedTrackGapBytes = 0x2BC;

    /// <summary>
    /// The number of bytes in a generated standard AmigaDOS encoded track.
    /// </summary>
    public const int EncodedTrackByteCount = (EncodedSectorBytes * AmigaDiskGeometry.SectorsPerTrack) + EncodedTrackGapBytes;

    private const uint MfmDataMask = 0x5555_5555;
    private static readonly int[] PhysicalSectorOrder = { 9, 10, 0, 1, 2, 3, 4, 5, 6, 7, 8 };

    /// <summary>
    /// Encodes one physical track from decoded sector media.
    /// </summary>
    /// <param name="disk">The source sector media.</param>
    /// <param name="cylinder">The zero-based cylinder number.</param>
    /// <param name="head">The zero-based head number.</param>
    /// <returns>A newly allocated encoded track byte array.</returns>
    public static byte[] EncodeTrack(IAmigaSectorDiskMedia disk, int cylinder, int head)
    {
        ArgumentNullException.ThrowIfNull(disk);
        if (cylinder < 0 || cylinder >= AmigaDiskGeometry.CylinderCount)
        {
            throw new ArgumentOutOfRangeException(nameof(cylinder));
        }

        if (head < 0 || head >= AmigaDiskGeometry.HeadCount)
        {
            throw new ArgumentOutOfRangeException(nameof(head));
        }

        var sectors = disk.SectorData.Length / (disk.Cylinders * disk.Heads * AmigaDiskGeometry.SectorSize);
        if (sectors is not (11 or 22)) throw new ArgumentException("AmigaDOS encoding requires 11 or 22 sectors per track.", nameof(disk));
        Span<byte> data = stackalloc byte[sectors * AmigaDiskGeometry.SectorSize];
        for (var sector = 0; sector < sectors; sector++)
            disk.ReadSector(cylinder, head, sector).Span.CopyTo(data.Slice(sector * AmigaDiskGeometry.SectorSize, AmigaDiskGeometry.SectorSize));
        return EncodeTrack(data, (cylinder * AmigaDiskGeometry.HeadCount) + head);
    }

    internal static byte[] EncodeTrack(ReadOnlySpan<byte> trackData, int trackNumber)
    {
        var sectors = trackData.Length / AmigaDiskGeometry.SectorSize;
        if (trackData.Length != sectors * AmigaDiskGeometry.SectorSize || sectors is not (11 or 22))
            throw new ArgumentException("AmigaDOS encoding requires 11 or 22 complete sectors.", nameof(trackData));
        var track = Enumerable.Repeat((byte)0xAA, EncodedTrackByteCount * (sectors / 11)).ToArray();
        var previousDataBit = false;
        for (var physicalIndex = 0; physicalIndex < sectors; physicalIndex++)
        {
            var sector = sectors == 11 ? PhysicalSectorOrder[physicalIndex] : (physicalIndex + 20) % sectors;
            var sectorsUntilGap = sectors - physicalIndex;
            EncodeSector(
                trackData.Slice(sector * AmigaDiskGeometry.SectorSize, AmigaDiskGeometry.SectorSize),
                track.AsSpan(physicalIndex * EncodedSectorBytes, EncodedSectorBytes),
                trackNumber,
                sector,
                sectorsUntilGap,
                ref previousDataBit);
        }

        // The first gap clock follows the last data bit from the final sector.
        if (previousDataBit) track[sectors * EncodedSectorBytes] = 0x2A;
        return track;
    }

    /// <summary>
    /// Creates an unformatted encoded track filled with standard gap bytes.
    /// </summary>
    /// <returns>A newly allocated unformatted track byte array.</returns>
    public static byte[] CreateUnformattedTrack()
    {
        return Enumerable.Repeat((byte)0xAA, EncodedTrackByteCount).ToArray();
    }

    private static void EncodeSector(ReadOnlySpan<byte> source, Span<byte> destination,
        int trackNumber, int sector, int sectorsUntilGap, ref bool previousDataBit)
    {
        destination.Fill(0xAA);
        if (previousDataBit) destination[0] = 0x2A;
        BigEndian.WriteUInt16(destination, 0x04, 0x4489);
        BigEndian.WriteUInt16(destination, 0x06, 0x4489);

        var header = 0xFF00_0000u | ((uint)trackNumber << 16) | ((uint)sector << 8) | (uint)sectorsUntilGap;
        Span<uint> headerAndLabel = stackalloc uint[10];
        WriteOddEvenPair(headerAndLabel, 0, header);

        for (var i = 0; i < 4; i++)
        {
            WriteOddEvenSplit(headerAndLabel, 2 + i, 6 + i, 0);
        }

        Span<uint> data = stackalloc uint[256];
        for (var i = 0; i < source.Length / 4; i++)
        {
            var value = BigEndian.ReadUInt32(source, i * 4, "ADF sector longword");
            WriteOddEvenSplit(data, i, 128 + i, value);
        }

        var headerChecksum = ComputeMfmChecksum(headerAndLabel);
        var dataChecksum = ComputeMfmChecksum(data);
        previousDataBit = true; // The second sync word ends with a one data bit.
        WriteMfmLongs(destination, 0x08, headerAndLabel, ref previousDataBit);
        WriteOddEvenPair(destination, 0x30, headerChecksum, ref previousDataBit);
        WriteOddEvenPair(destination, 0x38, dataChecksum, ref previousDataBit);
        WriteMfmLongs(destination, 0x40, data, ref previousDataBit);
    }

    private static void WriteOddEvenPair(Span<uint> destination, int offset, uint value)
    {
        destination[offset] = Odd(value);
        destination[offset + 1] = Even(value);
    }

    private static void WriteOddEvenSplit(Span<uint> destination, int oddOffset, int evenOffset, uint value)
    {
        destination[oddOffset] = Odd(value);
        destination[evenOffset] = Even(value);
    }

    private static void WriteOddEvenPair(Span<byte> destination, int offset, uint value, ref bool previousDataBit)
    {
        WriteMfmLong(destination, offset, Odd(value), ref previousDataBit);
        WriteMfmLong(destination, offset + 4, Even(value), ref previousDataBit);
    }

    private static void WriteMfmLongs(Span<byte> destination, int offset, ReadOnlySpan<uint> values, ref bool previousDataBit)
    {
        for (var i = 0; i < values.Length; i++)
        {
            WriteMfmLong(destination, offset + (i * 4), values[i], ref previousDataBit);
        }
    }

    private static void WriteMfmLong(Span<byte> destination, int offset, uint dataBits, ref bool previousDataBit)
    {
        BigEndian.WriteUInt32(destination, offset, EncodeMfmDataBits(dataBits, ref previousDataBit));
    }

    private static uint EncodeMfmDataBits(uint dataBits, ref bool previousDataBit)
    {
        dataBits &= MfmDataMask;
        var result = dataBits;
        for (var dataBit = 30; dataBit >= 0; dataBit -= 2)
        {
            var currentDataBit = ((dataBits >> dataBit) & 1) != 0;
            if (!previousDataBit && !currentDataBit)
            {
                result |= 1u << (dataBit + 1);
            }

            previousDataBit = currentDataBit;
        }

        return result;
    }

    private static uint ComputeMfmChecksum(ReadOnlySpan<uint> encodedLongs)
    {
        var checksum = 0u;
        for (var offset = 0; offset < encodedLongs.Length; offset++)
        {
            checksum ^= encodedLongs[offset];
        }

        return checksum & MfmDataMask;
    }

    private static uint Odd(uint value)
    {
        return (value >> 1) & MfmDataMask;
    }

    private static uint Even(uint value)
    {
        return value & MfmDataMask;
    }
}
