// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace CopperMod.Amiga.Lightweight;

// A cold, positional, little-endian wire format. Only explicit device fields cross this
// boundary. Host objects, types, pointers and file names are never deserialized.
internal sealed class LightweightStatePort(Stream stream, bool loading)
{
    internal const int Version = 1;
    private static ReadOnlySpan<byte> Magic => "CSPSTATE"u8;
    private const long MaxBytes = 8L << 30;
    private long _remaining = MaxBytes;
    internal bool Loading { get; } = loading;
    private readonly List<Action> _afterWrite = [];
    internal void AfterWrite(Action commit) => _afterWrite.Add(commit);

    internal static void Write(Stream destination, Action<LightweightStatePort> encode, bool commit = true)
    {
        CheckHost();
        using var hash = SHA256.Create();
        using var hashed = new CryptoStream(destination, hash, CryptoStreamMode.Write, leaveOpen: true);
        hashed.Write(Magic);
        hashed.Write(BitConverter.GetBytes(Version));
        LightweightStatePort port;
        using (var compressed = new BrotliStream(hashed, CompressionLevel.Fastest, leaveOpen: true))
        {
            port = new LightweightStatePort(compressed, false);
            encode(port);
            port.Value(0x5AEB0D0A);
        }
        hashed.FlushFinalBlock();
        destination.Write(hash.Hash!);
        destination.Flush();
        if (commit) foreach (var action in port._afterWrite) action();
    }

    internal static void Read(Stream source, Action<LightweightStatePort> decode)
    {
        CheckHost();
        if (!source.CanRead || !source.CanSeek)
            throw new ArgumentException("Loading a save state needs a readable, seekable stream.", nameof(source));
        var start = source.Position;
        var length = source.Length - start - SHA256.HashSizeInBytes;
        Check(length is > 12 and <= MaxBytes, "Truncated or oversized save state.");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[65536];
        for (long offset = 0; offset < length;)
        {
            var n = (int)Math.Min(length - offset, buffer.Length);
            source.ReadExactly(buffer, 0, n);
            hash.AppendData(buffer, 0, n);
            offset += n;
        }
        source.ReadExactly(buffer, 0, SHA256.HashSizeInBytes);
        Check(hash.GetHashAndReset().AsSpan().SequenceEqual(buffer.AsSpan(0, SHA256.HashSizeInBytes)),
            "Save state checksum mismatch.");
        source.Position = start;
        source.ReadExactly(buffer, 0, 12);
        Check(buffer.AsSpan(0, 8).SequenceEqual(Magic), "Invalid save state.");
        Check(BitConverter.ToInt32(buffer, 8) == Version, "Unsupported save state version.");
        using var compressed = new BrotliStream(source, CompressionMode.Decompress, leaveOpen: true);
        var port = new LightweightStatePort(compressed, true);
        decode(port);
        Check(port.Value(0) == 0x5AEB0D0A && compressed.ReadByte() == -1, "Save state layout mismatch.");
    }

    private static void CheckHost()
    {
        if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("Save states require a little-endian host.");
    }

    internal static void Check(bool success, string message = "Invalid device state.")
    {
        if (!success) throw new InvalidDataException(message);
    }

    internal void Transfer(Span<byte> bytes)
    {
        _remaining -= bytes.Length;
        Check(_remaining >= 0, "Save state exceeds the size limit.");
        if (Loading) stream.ReadExactly(bytes);
        else stream.Write(bytes);
    }

    internal T Value<T>(T value) where T : unmanaged
    {
        Transfer(MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref value, 1)));
        return value;
    }

    internal bool Value(bool value) => Value(value ? (byte)1 : (byte)0) switch
    {
        0 => false, 1 => true, _ => throw new InvalidDataException("Invalid flag.")
    };

    internal T? Optional<T>(T? value) where T : unmanaged =>
        Value(value.HasValue) ? Value(value.GetValueOrDefault()) : null;

    internal int Count(int count, int max)
    {
        var result = Value(count);
        Check((uint)result <= (uint)max, "Invalid save state length.");
        return result;
    }

    internal void Match<T>(T expected, string item = "hardware") where T : unmanaged
    {
        if (!EqualityComparer<T>.Default.Equals(Value(expected), expected))
            throw new InvalidDataException($"Save state {item} mismatch.");
    }

    internal void Identity(ReadOnlySpan<byte> digest, string item)
    {
        Match(digest.Length);
        Span<byte> actual = stackalloc byte[SHA256.HashSizeInBytes];
        digest.CopyTo(actual);
        Transfer(actual);
        Check(actual.SequenceEqual(digest), $"Save state {item} has changed or is missing.");
    }

    internal void Block<T>(T[] data) where T : unmanaged
    {
        Match(data.Length);
        Transfer(MemoryMarshal.AsBytes(data.AsSpan()));
    }

    internal T[] Buffer<T>(T[] data, int max) where T : unmanaged
    {
        var count = Count(data.Length, max);
        if (Loading && count != data.Length) data = new T[count];
        Transfer(MemoryMarshal.AsBytes(data.AsSpan()));
        return data;
    }

    internal string? Text(string? text) => Value(text is not null)
        ? Encoding.UTF8.GetString(Buffer(Loading ? [] : Encoding.UTF8.GetBytes(text!), 65536)) : null;
}
