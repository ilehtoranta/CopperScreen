using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;

namespace CopperScreen;

// Encodes the guest raster without passing it through a window, graphics
// device, display scaler or color management.
internal static class CopperScreenPng
{
    private static readonly uint[] CrcTable = CreateTable();

    internal static void Encode(MemoryStream output, ReadOnlySpan<int> pixels, int width, int height)
    {
        if (width <= 0 || height <= 0 || checked(width * height) != pixels.Length)
            throw new InvalidDataException("A completed picture is required.");
        output.SetLength(0);
        output.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var header = Start(output, "IHDR"u8);
        WriteInt(output, width);
        WriteInt(output, height);
        output.Write([8, 2, 0, 0, 0]);
        Finish(output, header);
        var data = Start(output, "IDAT"u8);
        var buffer = ArrayPool<byte>.Shared.Rent(checked(width * 3 + 1));
        try
        {
            using var compressor = new ZLibStream(output, CompressionLevel.Fastest, leaveOpen: true);
            var row = buffer.AsSpan(0, width * 3 + 1);
            row[0] = 0;
            for (var y = 0; y < height; y++)
            {
                var source = pixels.Slice(y * width, width);
                if (y != 0 && source.SequenceEqual(pixels.Slice((y - 1) * width, width)))
                {
                    if (row[0] != 2)
                    {
                        row[1..].Clear();
                        row[0] = 2; // Up. Repeated scan lines have no residual.
                    }
                }
                else
                {
                    row[0] = 0;
                    var offset = 1;
                    foreach (var color in source)
                    {
                        row[offset++] = (byte)(color >> 16);
                        row[offset++] = (byte)(color >> 8);
                        row[offset++] = (byte)color;
                    }
                }
                compressor.Write(row);
            }
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
        Finish(output, data);
        Finish(output, Start(output, "IEND"u8));
    }

    private static int Start(MemoryStream stream, ReadOnlySpan<byte> type)
    {
        var offset = checked((int)stream.Position);
        WriteInt(stream, 0);
        stream.Write(type);
        return offset;
    }

    private static void Finish(MemoryStream stream, int start)
    {
        var data = stream.GetBuffer().AsSpan(start, checked((int)stream.Position - start));
        BinaryPrimitives.WriteInt32BigEndian(data, data.Length - 8);
        uint crc = uint.MaxValue;
        foreach (var b in data[4..]) crc = CrcTable[(byte)(crc ^ b)] ^ (crc >> 8);
        WriteInt(stream, unchecked((int)~crc));
    }

    private static void WriteInt(Stream stream, int value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        stream.Write(bytes);
    }

    private static uint[] CreateTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            var n = i;
            for (var j = 0; j < 8; j++) n = (n & 1) != 0 ? 0xedb88320 ^ (n >> 1) : n >> 1;
            table[i] = n;
        }
        return table;
    }
}
