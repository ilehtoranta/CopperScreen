// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace CopperDisk;

internal sealed partial class AmigaHardfile
{
    // Ordinary mounts continue to use direct I/O. Once a checkpoint depends on
    // this base, live writes go to a persistent journal beside it. A restored
    // machine forks the saved sectors in memory and never publishes to that journal.
    private Dictionary<long, byte[]>? _privateSectors;
    private AmigaHardfile? _archivedBase;
    internal string? StateBaseDirectory { get; private set; }
    private bool HasOverlay => _privateSectors is not null || _backing.Journal is not null;
    private string JournalPath => Path + ".copper-delta";
    internal bool IsPrivate => _privateSectors is not null;
    internal bool MatchesPath(string fullPath) =>
        string.Equals(Path, fullPath, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    internal AmigaHardfileConfiguration ForResume() => new(Unit, Path, ReadOnly, mountMode: MountMode, partition: Partition)
    {
        ExposeBootNode = ExposeBootNode, SparseStorage = _sparseDiscard,
        StateBaseDirectory = StateBaseDirectory, IoHook = _ioHook, ResumeMounted = true, IsolatedBase = _isolatedBase
    };

    // The old handle can be released at insertion. Its changed sectors travel
    // with the private session, even across a subsequent save and restore.
    internal sealed record DetachedDisk(byte[] Digest, long Capacity, bool Generated, Dictionary<long, byte[]> Changes);

    internal DetachedDisk DetachPrivateMedium()
    {
        if (_privateSectors == null) throw new InvalidOperationException("No private hardfile to detach.");
        var digest = BaseDigest();
        ProtectBase(digest);
        return new(digest, SectorCount, StateBaseDirectory != null, _privateSectors);
    }

    private void AttachPrivateMedium(DetachedDisk? previous)
    {
        if (_ioHook is not null)
            throw new NotSupportedException("A hardfile with an external I/O hook cannot be checkpointed.");
        if (previous != null)
        {
            if (previous.Generated != (StateBaseDirectory != null))
                throw new InvalidDataException("The private hardfile base policy has changed.");
            if (previous.Generated) SelectGeneratedBase(previous.Digest);
            if (SectorCount != previous.Capacity || !BaseDigest().AsSpan().SequenceEqual(previous.Digest))
                throw new InvalidDataException($"The base disk for '{Path}' has changed.");
            _privateSectors = previous.Changes;
            return;
        }

        // A newly selected image can already have a live journal. Seed the
        // private view from it once, without committing any subsequent writes.
        var changes = new Dictionary<long, byte[]>();
        if (_backing.Journal is { } journal)
            foreach (var sector in journal.Sectors)
                changes.Add(sector, ReadBytes(sector * SectorSize, SectorSize));
        _privateSectors = changes;
    }

    internal IEnumerable<long> ChangedSectors => _privateSectors is not null
        ? _privateSectors.Keys : _backing.Journal?.Sectors ?? Enumerable.Empty<long>();

    internal byte[] BaseDigest()
    {
        if (_archivedBase is not null) return _archivedBase.BaseDigest();
        if (_ioHook is not null)
            throw new NotSupportedException("A hardfile with an external I/O hook cannot be checkpointed.");
        Flush();
        var position = _stream.Position;
        try
        {
            _stream.Position = 0;
            return SHA256.HashData(_stream);
        }
        finally { _stream.Position = position; }
    }

    private void OpenExistingJournal()
    {
        if (!AmigaHardfileImage.HasSnapshotJournal(Path)) return;
        _backing.Journal = SectorJournal.Open(JournalPath, !_stream.CanWrite, BaseDigest(), SectorCount);
    }

    internal void ProtectBase(byte[] digest)
    {
        if (_isolatedBase) return; // Longplay already owns an immutable verified base.
        // The journal can outlive an external edit to a managed archive.
        // Every slot must refer to a verified, independently readable base.
        if (StateBaseDirectory is not null)
        {
            ArchiveGeneratedBase(digest);
            if (IsPrivate) return;
        }
        // A newly inserted disk may be private before it has ever been
        // checkpointed live. Future boots must also preserve the base.
        if (ReadOnly || _backing.Journal != null) return;
        _backing.Journal = SectorJournal.Create(JournalPath, digest, SectorCount);
    }

    // A WHDLoad session rebuilds its boot disk and deletes the staging tree on
    // shutdown. Save one immutable copy per distinct base outside that tree.
    // The host chooses the per-title directory. The state supplies only a hash.
    private string ArchivePath(byte[] digest)
    {
        if (StateBaseDirectory is null || digest.Length != SHA256.HashSizeInBytes)
            throw new InvalidDataException("A private boot-disk base is unavailable.");
        return System.IO.Path.Combine(StateBaseDirectory, Convert.ToHexString(digest) + ".hdf");
    }

    private void ArchiveGeneratedBase(byte[] digest)
    {
        var path = ArchivePath(digest);
        Directory.CreateDirectory(StateBaseDirectory!);
        if (AmigaHardfileImage.HasSnapshotJournal(path) ||
            _archivedBase is not null && !string.Equals(System.IO.Path.GetFullPath(path), _archivedBase.Path, StringComparison.Ordinal))
            throw new InvalidDataException("The private boot-disk base has changed.");
        if (File.Exists(path))
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("The private boot-disk base cannot be a symbolic link.");
            using var existing = File.OpenRead(path);
            if (!SHA256.HashData(existing).AsSpan().SequenceEqual(digest))
                throw new InvalidDataException("The private boot-disk base has changed.");
            return;
        }
        // A restored disk may have a completely different live HDF behind it.
        if (_archivedBase is not null)
            throw new InvalidDataException("The private boot-disk base is missing.");
        var pending = path + ".new-" + Guid.NewGuid().ToString("N");
        bool owned = false;
        var position = _stream.Position;
        try
        {
            using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                owned = true;
                _stream.Position = 0;
                _stream.CopyTo(output);
                output.Flush(true);
            }
            File.Move(pending, path);
            owned = false;
        }
        finally
        {
            _stream.Position = position;
            if (owned) File.Delete(pending);
        }
    }

    internal void SelectGeneratedBase(byte[] digest)
    {
        var path = ArchivePath(digest);
        if (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
            AmigaHardfileImage.HasSnapshotJournal(path))
            throw new InvalidDataException("The private boot-disk base is missing or has changed.");
        _archivedBase?.Dispose();
        _archivedBase = Open(new(Unit, path, readOnly: true));
    }

    internal void ForkSnapshot()
    {
        _privateSectors = new();
    }

    internal void LoadChangedSector(long sector, byte[] bytes)
    {
        if (_privateSectors is null || (ulong)sector >= (ulong)SectorCount || bytes.Length != SectorSize ||
            !_privateSectors.TryAdd(sector, bytes))
            throw new InvalidDataException("Invalid or duplicate hardfile sector in save state.");
    }

    private void ReadOverlay(long offset, Span<byte> destination)
    {
        while (!destination.IsEmpty)
        {
            var sector = offset / SectorSize;
            var skip = (int)(offset % SectorSize);
            var count = Math.Min(destination.Length, SectorSize - skip);
            var target = destination[..count];
            if (_privateSectors is not null)
            {
                if (_privateSectors.TryGetValue(sector, out var bytes)) bytes.AsSpan(skip, count).CopyTo(target);
                else ReadBase(offset, target);
            }
            else if (!_backing.Journal!.TryRead(sector, skip, target)) ReadBase(offset, target);
            offset += count;
            destination = destination[count..];
        }
    }

    private void WriteOverlay(long offset, ReadOnlySpan<byte> source)
    {
        Span<byte> data = stackalloc byte[SectorSize];
        while (!source.IsEmpty)
        {
            var sector = offset / SectorSize;
            var skip = (int)(offset % SectorSize);
            var count = Math.Min(source.Length, SectorSize - skip);
            if (count != SectorSize) ReadOverlay(offset - skip, data);
            source[..count].CopyTo(data[skip..]);
            if (_privateSectors is not null)
            {
                if (!_privateSectors.TryGetValue(sector, out var target))
                    _privateSectors.Add(sector, target = new byte[SectorSize]);
                data.CopyTo(target);
            }
            else _backing.Journal!.Append(sector, data);
            source = source[count..];
            offset += count;
        }
    }

    // Only the most recent record per sector needs an in-memory offset. Fixed
    // length records have their own checksum so torn or edited files fail closed.
    private sealed class SectorJournal(FileStream file) : IDisposable
    {
        private const int HeaderSize = 48;
        private const int PayloadSize = sizeof(long) + SectorSize;
        private const int RecordSize = PayloadSize + SHA256.HashSizeInBytes;
        private readonly Dictionary<long, long> _offsets = new();
        internal IEnumerable<long> Sectors => _offsets.Keys;

        private static byte[] Header(byte[] digest, long count)
        {
            var header = new byte[HeaderSize];
            "CSDISK01"u8.CopyTo(header);
            BinaryPrimitives.WriteInt64LittleEndian(header.AsSpan(8), count);
            digest.CopyTo(header, 16);
            return header;
        }

        internal static SectorJournal Create(string path, byte[] digest, long count)
        {
            var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
            try
            {
                stream.Write(Header(digest, count));
                stream.Flush(true);
                return new(stream);
            }
            catch
            {
                stream.Dispose();
                File.Delete(path);
                throw;
            }
        }

        internal static SectorJournal Open(string path, bool readOnly, byte[] digest, long count)
        {
            var stream = new FileStream(path, FileMode.Open, readOnly ? FileAccess.Read : FileAccess.ReadWrite,
                readOnly ? FileShare.ReadWrite : FileShare.Read);
            try
            {
                Span<byte> record = stackalloc byte[RecordSize];
                Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
                if (stream.Length < HeaderSize || (stream.Length - HeaderSize) % RecordSize != 0)
                    throw new InvalidDataException($"Truncated hardfile journal '{path}'.");
                stream.ReadExactly(record[..HeaderSize]);
                if (!record[..HeaderSize].SequenceEqual(Header(digest, count)))
                    throw new InvalidDataException($"The base disk for '{path}' has changed.");
                var result = new SectorJournal(stream);
                while (stream.Position < stream.Length)
                {
                    var offset = stream.Position;
                    stream.ReadExactly(record);
                    var sector = BinaryPrimitives.ReadInt64LittleEndian(record);
                    SHA256.HashData(record[..PayloadSize], hash);
                    if ((ulong)sector >= (ulong)count || !hash.SequenceEqual(record[PayloadSize..]))
                        throw new InvalidDataException($"Invalid sector in hardfile journal '{path}'.");
                    result._offsets[sector] = offset + sizeof(long);
                }
                return result;
            }
            catch { stream.Dispose(); throw; }
        }

        internal bool TryRead(long sector, int skip, Span<byte> target)
        {
            if (!_offsets.TryGetValue(sector, out var offset)) return false;
            file.Position = offset + skip;
            file.ReadExactly(target);
            return true;
        }

        internal void Append(long sector, ReadOnlySpan<byte> data)
        {
            Span<byte> record = stackalloc byte[RecordSize];
            BinaryPrimitives.WriteInt64LittleEndian(record, sector);
            data.CopyTo(record[sizeof(long)..]);
            SHA256.HashData(record[..PayloadSize], record[PayloadSize..]);
            var end = file.Length;
            file.Position = end;
            try { file.Write(record); }
            catch { file.SetLength(end); throw; }
            _offsets[sector] = end + sizeof(long);
        }

        internal void Flush() => file.Flush(flushToDisk: true);
        // A slot already owns its sector versions. At the final close,
        // rewrite an overgrown live journal using only its latest records.
        // The base disk's exclusive writer is held until after Dispose.
        public void Dispose()
        {
            string? pending = null;
            bool owned = false;
            var path = file.Name;
            try
            {
                bool ready;
                try
                {
                    if (!file.CanWrite || file.Length < HeaderSize + 4096L * RecordSize ||
                        file.Length < HeaderSize + 2L * _offsets.Count * RecordSize) return;
                    file.Flush(flushToDisk: true);
                    pending = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    ready = TryCompact(pending, ref owned);
                }
                finally { file.Dispose(); }
                if (!ready) return;
                try
                {
                    File.Replace(pending, path, null);
                    owned = false;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // A concurrent reader can prevent replacement. The original
                    // journal has already been flushed and remains authoritative.
                }
            }
            finally
            {
                if (owned && pending is not null)
                {
                    try { File.Delete(pending); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
            }
        }

        private bool TryCompact(string pending, ref bool owned)
        {
            try
            {
                using var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                owned = true;
                Span<byte> record = stackalloc byte[RecordSize];
                Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
                file.Position = 0;
                file.ReadExactly(record[..HeaderSize]);
                output.Write(record[..HeaderSize]);
                foreach (var (sector, offset) in _offsets)
                {
                    file.Position = offset - sizeof(long);
                    file.ReadExactly(record);
                    SHA256.HashData(record[..PayloadSize], digest);
                    if (BinaryPrimitives.ReadInt64LittleEndian(record) != sector ||
                        !record[PayloadSize..].SequenceEqual(digest)) return false;
                    output.Write(record);
                }
                output.Flush(flushToDisk: true);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Out of space or a read-only directory can defer compaction.
                return false;
            }
        }
    }
}
