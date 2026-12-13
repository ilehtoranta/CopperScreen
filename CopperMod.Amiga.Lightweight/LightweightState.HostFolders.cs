// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using System.Security.Cryptography;
using System.Text;

namespace CopperMod.Amiga.Lightweight;

internal sealed partial class LightweightHostFsController
{
    private const int MaxEntries = 262144;
    private List<DirectoryInfo>? _snapshotDirectories;

    internal void Transfer(LightweightStatePort p)
    {
        TransferBoard(p);
        if (!p.Loading) FlushPersistentStorage();
        p.Match(_volumes.Count, "shared folder count");
        for (var index = 0; index < _volumes.Count; index++)
        {
            var volume = _volumes[index];
            var backing = volume.Backing;
            var config = backing.Configuration;
            LightweightStatePort.Check(p.Text(config.DeviceName) == config.DeviceName &&
                p.Text(config.VolumeName) == config.VolumeName &&
                p.Optional(config.BootPriority) == config.BootPriority, "Shared volume mismatch.");
            p.Match(config.ReadOnly, "shared folder access");
            p.Match(config.SnapshotOnRestore, "shared folder policy");
            if (config.SnapshotOnRestore)
            {
                if (p.Loading)
                {
                    var copy = Directory.CreateTempSubdirectory("CopperScreen-Saves-");
                    (_snapshotDirectories ??= []).Add(copy);
                    backing = new LightweightHostDirectory(config with { Path = copy.FullName });
                    volume = _volumes[index] = new Volume(backing);
                }
                TransferDrawer(p, backing);
            }
            else
            {
                p.Identity(Fingerprint(backing), $"shared folder '{backing.Root}'");
            }
            volume.Device = p.Value(volume.Device);
            volume.Node = p.Value(volume.Node);
            volume.Port = p.Value(volume.Port);
        }
        _nextHandle = p.Value(_nextHandle);
        _nextEnumeration = p.Value(_nextEnumeration);
        _copy = p.Value(_copy);
        _exec = p.Value(_exec);
        _expansion = p.Value(_expansion);
        _configDev = p.Value(_configDev);
        _registered = p.Value(_registered);
        _currentPort = p.Value(_currentPort);
        LastError = p.Text(LastError);
        if (p.Loading) ReopenHandles(p);
        else SaveHandles(p);
    }

    private void ReleaseSnapshotDirectories()
    {
        if (_snapshotDirectories is null) return;
        foreach (var directory in _snapshotDirectories)
        {
            try { directory.Delete(recursive: true); }
            catch (DirectoryNotFoundException) { }
        }
        _snapshotDirectories.Clear();
    }

    private static IEnumerable<string> Walk(LightweightHostDirectory backing, string directory, int depth = 0)
    {
        LightweightStatePort.Check(depth <= 128, "Shared folder nesting is too deep.");
        using var lease = backing.Lease(directory);
        foreach (var item in Directory.EnumerateFileSystemEntries(directory).Order(StringComparer.Ordinal))
        {
            var attributes = System.IO.File.GetAttributes(item);
            LightweightStatePort.Check((attributes & FileAttributes.ReparsePoint) == 0,
                $"Cannot snapshot a link in '{backing.Root}'.");
            yield return item;
            if ((attributes & FileAttributes.Directory) != 0)
                foreach (var child in Walk(backing, item, depth + 1)) yield return child;
        }
    }

    private static byte[] Fingerprint(LightweightHostDirectory backing)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        // The guest sees the volume date and each FIB's modification date
        // through Examine/ExNext. A date-only edit can invalidate these too.
        hash.AppendData(BitConverter.GetBytes(Directory.GetLastWriteTimeUtc(backing.Root).Ticks));
        foreach (var item in Walk(backing, backing.Root))
        {
            var name = Encoding.UTF8.GetBytes(Relative(backing, item));
            hash.AppendData(BitConverter.GetBytes(name.Length));
            hash.AppendData(name);
            hash.AppendData(BitConverter.GetBytes(System.IO.File.GetLastWriteTimeUtc(item).Ticks));
            if (Directory.Exists(item)) hash.AppendData([0]);
            else
            {
                hash.AppendData([1]);
                using var input = backing.Open(item, FileMode.Open, FileAccess.Read);
                hash.AppendData(SHA256.HashData(input));
            }
        }
        return hash.GetHashAndReset();
    }

    private static void TransferDrawer(LightweightStatePort p, LightweightHostDirectory backing)
    {
        const long maxBytes = 512L * 1024 * 1024;
        var rootTime = new DateTime(p.Value(p.Loading ? 0L : Directory.GetLastWriteTimeUtc(backing.Root).Ticks), DateTimeKind.Utc);
        var entries = p.Loading ? [] : Walk(backing, backing.Root).Take(MaxEntries + 1).ToArray();
        var count = p.Count(entries.Length, MaxEntries);
        long total = 0;
        var buffer = new byte[65536];
        var times = new List<(string Path, DateTime Time)>();
        for (var i = 0; i < count; i++)
        {
            var name = p.Text(p.Loading ? null : Relative(backing, entries[i]));
            var path = Child(backing, name);
            var directory = p.Value(!p.Loading && Directory.Exists(path));
            var modified = new DateTime(p.Value(p.Loading ? 0L : System.IO.File.GetLastWriteTimeUtc(path).Ticks), DateTimeKind.Utc);
            if (p.Loading) times.Add((path, modified));
            using var lease = backing.Lease(Path.GetDirectoryName(path)!);
            if (directory)
            {
                if (p.Loading) Directory.CreateDirectory(path);
                continue;
            }
            using var file = p.Loading ? backing.Open(path, FileMode.CreateNew, FileAccess.Write)
                                       : backing.Open(path, FileMode.Open, FileAccess.Read);
            var length = p.Value(file.Length);
            LightweightStatePort.Check(length >= 0 && length <= maxBytes - total, "Save drawer is too large.");
            total += length;
            while (length > 0)
            {
                var chunk = buffer.AsSpan(0, (int)Math.Min(length, buffer.Length));
                if (!p.Loading) file.ReadExactly(chunk);
                p.Transfer(chunk);
                if (p.Loading) file.Write(chunk);
                length -= chunk.Length;
            }
        }
        // Parent directory timestamps must be set after creating descendants.
        for (var i = times.Count - 1; i >= 0; i--)
        {
            var (path, time) = times[i];
            if (Directory.Exists(path)) Directory.SetLastWriteTimeUtc(path, time);
            else System.IO.File.SetLastWriteTimeUtc(path, time);
        }
        if (p.Loading) Directory.SetLastWriteTimeUtc(backing.Root, rootTime);
    }

    private static string Relative(LightweightHostDirectory backing, string path) =>
        Path.GetRelativePath(backing.Root, path).Replace(Path.DirectorySeparatorChar, '/');

    private static string Child(LightweightHostDirectory backing, string? name, bool rootAllowed = false)
    {
        if (name == "." && rootAllowed) return backing.Root;
        if (string.IsNullOrEmpty(name) || Path.IsPathRooted(name) || name.Contains('\\') || name.Contains(':'))
            throw new InvalidDataException("Invalid relative path in save.");
        var path = backing.Root;
        var segments = name.Split('/');
        LightweightStatePort.Check(segments.Length <= 129);
        foreach (var part in segments)
        {
            if (part is "" or "." or ".." || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                OperatingSystem.IsWindows() && (part.EndsWith(' ') || part.EndsWith('.') ||
                    LightweightHostDirectory.WindowsDeviceName(part)))
                throw new InvalidDataException("Invalid name in save.");
            path = Path.Combine(path, part);
        }
        return path;
    }

    private void SaveHandles(LightweightStatePort p)
    {
        p.Count(_locks.Count, MaxEntries);
        foreach (var (key, entry) in _locks)
        {
            p.Value(key);
            p.Value(_volumes.IndexOf(entry.Volume));
            p.Text(Relative(entry.Volume.Backing, entry.Path));
            p.Value(entry.Access);
        }
        p.Count(_files.Count, MaxEntries);
        foreach (var (key, file) in _files)
        {
            p.Value(key);
            p.Value(_volumes.IndexOf(file.Volume));
            p.Text(Relative(file.Volume.Backing, file.Path));
            p.Value(file.Access);
            p.Value(file.Stream.CanWrite);
            p.Value(file.Stream.Position);
        }
        p.Count(_enumerations.Count, MaxEntries);
        foreach (var (key, entry) in _enumerations)
        {
            p.Value(key);
            p.Value(entry.Lock);
            p.Value(entry.Index);
            p.Count(entry.Paths.Count, MaxEntries);
            var folder = _locks[entry.Lock].Volume.Backing;
            foreach (var path in entry.Paths) p.Text(Relative(folder, path));
        }
    }

    private void ReopenHandles(LightweightStatePort p)
    {
        var count = p.Count(0, MaxEntries);
        for (var i = 0; i < count; i++)
        {
            var key = p.Value(0u);
            var volume = _volumes[p.Count(0, _volumes.Count - 1)];
            var path = Child(volume.Backing, p.Text(null), rootAllowed: true);
            using var lease = volume.Backing.Lease(Directory.Exists(path) ? path : Path.GetDirectoryName(path)!);
            LightweightStatePort.Check(Directory.Exists(path) || System.IO.File.Exists(path), "A locked path no longer exists.");
            _locks.Add(key, new(volume, path, p.Value(0)));
        }
        count = p.Count(0, MaxEntries);
        for (var i = 0; i < count; i++)
        {
            var key = p.Value(0u);
            var volume = _volumes[p.Count(0, _volumes.Count - 1)];
            var backing = volume.Backing;
            var path = Child(backing, p.Text(null));
            var access = p.Value(0);
            var writable = p.Value(false);
            var position = p.Value(0L);
            LightweightStatePort.Check((!writable || !backing.Configuration.ReadOnly) && position is >= 0 and <= int.MaxValue);
            using var lease = backing.Lease(Path.GetDirectoryName(path)!);
            var stream = backing.Open(path, FileMode.Open, writable ? FileAccess.ReadWrite : FileAccess.Read);
            try
            {
                stream.Position = position;
                _files.Add(key, new(volume, path, stream, access));
            }
            catch { stream.Dispose(); throw; }
        }
        count = p.Count(0, MaxEntries);
        for (var i = 0; i < count; i++)
        {
            var key = p.Value(0u);
            var owner = p.Value(0u);
            var index = p.Value(0);
            var entries = p.Count(0, MaxEntries);
            var folder = _locks[owner].Volume.Backing;
            var paths = new List<string>(entries);
            for (var j = 0; j < entries; j++) paths.Add(Child(folder, p.Text(null)));
            LightweightStatePort.Check((uint)index <= (uint)entries);
            _enumerations.Add(key, new(owner, paths) { Index = index });
        }
    }
}
