// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using System.Security.Cryptography;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

// Ordinary floppy writes live on the emulated tracks. Only an explicit export
// over the same file can remove a slot's base. Retain the replaced ADF once
// and associate each published version of that path with the same originals.
// Slots and the index supply fixed-size digests, never paths.
internal static class CopperScreenFloppyHistory
{
    internal sealed record Mount(byte[] Original, byte[] Head, byte[] Selector)
    {
        internal static Mount Attach(CopperScreenAdfImage image, byte[] selector)
        {
            var digest = SHA256.HashData(image.Data);
            return new(digest, digest, selector);
        }

        internal static bool IsLooseAdf(string path) =>
            Path.GetExtension(path).Equals(".adf", StringComparison.OrdinalIgnoreCase) &&
            !CopperScreenDiskImageArchive.TrySplitEntryPath(path, out _, out _);

        internal void VerifyHead(string path)
        {
            byte[] digest;
            if (CopperScreenDiskImageArchive.TrySplitEntryPath(path, out _, out _) ||
                Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                // Compare the selected member, independent of the order and
                // compression of other members in this archive.
                digest = SHA256.HashData(CopperScreenDiskImageArchive.LoadDiskImage(path).Data);
            }
            else
            {
                using var input = File.OpenRead(path);
                if (input.Length is <= 0 or > CopperScreenAdfImage.MaximumImageSize)
                    throw new InvalidDataException($"Invalid disk image {path}.");
                digest = SHA256.HashData(input);
            }
            if (!Head.AsSpan().SequenceEqual(digest))
                throw new InvalidDataException($"The disk image has changed: {path}");
        }
    }

    private static string History(string slots, Mount mount)
    {
        var key = Convert.ToHexString(mount.Selector);
        var directory = new DirectoryInfo(slots);
        // Share versions between games using the same physical disk. For a
        // standalone slot directory keep the history inside that directory.
        var root = directory.Parent?.Name == "States" ? directory.Parent.FullName : directory.FullName;
        return Path.Combine(root, "Floppies", key);
    }

    private static string Index(string directory, byte[] head)
        => Path.Combine(directory, Convert.ToHexString(head) + ".id");

    private static string Archive(string directory, byte[] group, ReadOnlySpan<byte> original)
        => Path.Combine(directory, Convert.ToHexString(group), Convert.ToHexString(original) + ".adf");

    private static byte[]? Group(string directory, byte[] head)
    {
        var index = Index(directory, head);
        CopperScreenAtomicFile.ValidateDestination(index);
        if (!File.Exists(index)) return null;
        using var stream = File.OpenRead(index);
        if (stream.Length != SHA256.HashSizeInBytes) throw new InvalidDataException("Invalid floppy history.");
        var bytes = new byte[SHA256.HashSizeInBytes];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static byte[] ReadVerified(string path, ReadOnlySpan<byte> digest)
    {
        using var input = File.OpenRead(path);
        if (input.Length is <= 0 or > CopperScreenAdfImage.MaximumImageSize)
            throw new InvalidDataException($"Invalid disk image {path}.");
        var bytes = new byte[(int)input.Length];
        input.ReadExactly(bytes);
        if (!SHA256.HashData(bytes).AsSpan().SequenceEqual(digest))
            throw new InvalidDataException($"Disk image changed: {path}");
        return bytes;
    }

    private static string OriginalPath(string slots, string disk, Mount mount, ReadOnlySpan<byte> expected)
    {
        if (expected.SequenceEqual(mount.Head)) return disk;
        var directory = History(slots, mount);
        var group = Group(directory, mount.Head);
        if (group == null) throw new InvalidDataException($"The disk image has changed: {disk}");
        var archive = Archive(directory, group, expected);
        CopperScreenAtomicFile.ValidateDestination(archive);
        if (!File.Exists(archive)) throw new InvalidDataException($"The original disk image is unavailable: {disk}");
        return archive;
    }

    internal static LightweightFloppyImage Resolve(string slots, string disk, Mount mount, ReadOnlySpan<byte> expected)
        => LightweightFloppyImage.Prepare(ReadVerified(OriginalPath(slots, disk, mount, expected), expected), disk);

    internal static void VerifyOriginal(string slots, string disk, Mount mount)
    {
        if (mount.Head.AsSpan().SequenceEqual(mount.Original)) return;
        var path = OriginalPath(slots, disk, mount, mount.Original);
        using var file = File.OpenRead(path);
        if (file.Length is <= 0 or > CopperScreenAdfImage.MaximumImageSize ||
            !mount.Original.AsSpan().SequenceEqual(SHA256.HashData(file)))
            throw new InvalidDataException($"The original disk image has changed: {disk}");
    }

    internal static Mount Publish(string slots, string disk, Mount mount, byte[] bytes)
    {
        CopperScreenAtomicFile.ValidateDestination(disk);
        var previous = ReadVerified(disk, mount.Head);
        var next = SHA256.HashData(bytes);
        if (next.AsSpan().SequenceEqual(mount.Head)) return mount;
        var directory = History(slots, mount);
        var group = Group(directory, mount.Head) ?? mount.Head;
        var archive = Archive(directory, group, mount.Head);
        CopperScreenAtomicFile.ValidateDestination(archive);
        Directory.CreateDirectory(Path.GetDirectoryName(archive)!);
        if (File.Exists(archive)) _ = ReadVerified(archive, mount.Head);
        else CopperScreenAtomicFile.Write(archive, previous);

        // Publish the immutable base and the next digest before replacing the
        // disk. A failure at any point leaves the preceding head loadable.
        var known = Group(directory, next);
        if (known == null) CopperScreenAtomicFile.Write(Index(directory, next), group);
        else if (!known.AsSpan().SequenceEqual(group))
            throw new IOException("This image belongs to a different floppy history. Export to a new file.");
        CopperScreenAtomicFile.Write(disk, bytes, overwrite: true);
        return mount with { Head = next };
    }
}
