// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using System.IO.Compression;
using System.Security.Cryptography;

namespace CopperScreen;

// Shared by the desktop and headless runner. Decode only the selected entry.
// A key belongs next to the file or its enclosing archive, never inside a ZIP.
internal static class NativeRomImage
{
    private const int MaximumRomImageSize = 16 * 1024 * 1024;
    private const int MaximumRomKeySize = 512 * 1024;

    internal static byte[] Read(string path, ZipArchiveEntry? entry = null)
    {
        using var source = entry?.Open() ?? File.OpenRead(path);
        long length = entry?.Length ?? source.Length;
        ReadOnlySpan<byte> header = "AMIROMTYPE1"u8;
        if (length < 0 || length > MaximumRomImageSize + header.Length)
            throw new InvalidDataException("This ROM image is too large.");

        var image = new byte[(int)length];
        source.ReadExactly(image);
        if (source.ReadByte() != -1) throw new InvalidDataException("The ROM size differs from its declared length.");
        if (!image.AsSpan().StartsWith(header))
        {
            if (length > MaximumRomImageSize) throw new InvalidDataException("This ROM image is too large.");
            return image;
        }

        string keyPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "rom.key");
        if (!File.Exists(keyPath))
            throw new InvalidDataException("This ROM is Amiga Forever encoded (AMIROMTYPE1). Put its rom.key file in the same folder, then select the ROM again.");

        using var keyFile = File.OpenRead(keyPath);
        var keyLength = keyFile.Length;
        if (keyLength is <= 0 or > MaximumRomKeySize)
            throw new InvalidDataException("The rom.key file beside this encoded ROM is empty or too large.");
        var key = new byte[(int)keyLength];
        try
        {
            keyFile.ReadExactly(key);
            var decoded = image.AsSpan(header.Length).ToArray();
            for (var i = 0; i < decoded.Length; i++)
                decoded[i] ^= key[i % key.Length];
            return decoded;
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
}
