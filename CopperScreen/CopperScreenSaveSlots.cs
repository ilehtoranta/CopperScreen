// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace CopperScreen;

internal sealed record CopperScreenSlotPreview(long Field, DateTimeOffset Saved, int[] Pixels)
{
    internal const int Width = 176, Height = 110;
    private const int Size = 24 + Width * Height * 4;
    private static ReadOnlySpan<byte> Magic => "CSSLOT03"u8;

    internal static void Write(Stream destination, long field, ReadOnlySpan<int> pixels, int width, int height)
    {
        var header = new byte[Size];
        Magic.CopyTo(header);
        BinaryPrimitives.WriteInt64LittleEndian(header.AsSpan(8), field);
        BinaryPrimitives.WriteInt64LittleEndian(header.AsSpan(16), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var thumbnail = MemoryMarshal.Cast<byte, int>(header.AsSpan(24));
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
                thumbnail[y * Width + x] = pixels[y * height / Height * width + x * width / Width];
        destination.Write(header);
        destination.Write(SHA256.HashData(header));
    }

    internal static CopperScreenSlotPreview Read(Stream input)
    {
        var header = new byte[Size];
        input.ReadExactly(header);
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        input.ReadExactly(hash);
        if (!header.AsSpan(0, 8).SequenceEqual(Magic) || !SHA256.HashData(header).AsSpan().SequenceEqual(hash))
            throw new InvalidDataException("This slot has an invalid or damaged preview.");
        return new(BinaryPrimitives.ReadInt64LittleEndian(header.AsSpan(8)),
            DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadInt64LittleEndian(header.AsSpan(16))),
            MemoryMarshal.Cast<byte, int>(header.AsSpan(24)).ToArray());
    }
}

internal sealed partial class CopperScreenRuntime
{
    internal string? StateDirectory(string dataDirectory) => _emulator is CopperScreenLightweightSession s
        ? Path.Combine(dataDirectory, "States", s.StateKey) : null;

    internal Task<CopperScreenCommandResult> SaveSlotAsync(string directory, int slot)
        => SlotCommandAsync(directory, slot, load: false);

    internal Task<CopperScreenCommandResult> LoadSlotAsync(string directory, int slot)
        => SlotCommandAsync(directory, slot, load: true);

    internal static string SlotPath(string directory, int slot) => Path.Combine(directory, slot switch
    {
        -1 => "previous.cps", 0 => "quick.cps", >= 1 and <= 5 => $"slot-{slot}.cps",
        _ => throw new ArgumentOutOfRangeException(nameof(slot))
    });

    private Task<CopperScreenCommandResult> SlotCommandAsync(string directory, int slot, bool load)
        => EnqueueAsync(session =>
        {
            if (session is not CopperScreenLightweightSession s)
                return new(false, "Start a Lightweight session to use save states.", CurrentState);
            if (s.IsDiskSwapPending) return new(false, "Wait for disk insertion to finish.", CurrentState);
            var path = SlotPath(directory, slot);
            var name = slot switch { -1 => "previous session", 0 => "quick slot", _ => $"slot {slot}" };
            try
            {
                if (load)
                {
                    if (!File.Exists(path)) return new(false, $"The {name} is empty.", CurrentState);
                    s.LoadSlot(path, SlotPath(directory, -1), interactive: true);
                    _audio?.DiscardQueuedSamples();
                    _audio?.SetPaused(s.IsPaused);
                }
                else
                {
                    if (slot < 0) return new(false, "The recovery slot is managed automatically.", CurrentState);
                    s.SaveSlot(path);
                }
                var message = load ? $"Loaded {name}. Save to a slot to keep private disk changes." :
                    $"Saved field {s.Machine.CompletedFrames:N0} to {name}.";
                session.SetStatusText(message);
                return new(true, message, CaptureState(0, _audio?.QueuedBufferCount ?? 0));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or
                UnauthorizedAccessException or NotSupportedException or ArgumentException or OverflowException)
            {
                return new(false, ex.Message, CurrentState);
            }
        });
}
