/*
 * Copyright (C) 2026 Ilkka Lehtoranta
 * SPDX-License-Identifier: MIT
 */

namespace CopperDisk;

/// <summary>Opens or inspects the logical sectors of a hardfile and creates dynamic VHDs.</summary>
public static class AmigaHardfileImage
{
    /// <summary>Create a blank dynamic VHD in an empty file and return its writable logical sectors.
    /// The caller owns the backing file and must keep it exclusively open for the lifetime of the returned stream.</summary>
    public static Stream CreateDynamicVhd(FileStream destination, long capacity)
    {
        ArgumentNullException.ThrowIfNull(destination);
        return new VhdStream(destination, VhdImage.CreateDynamic(destination, capacity), leaveOpen: true);
    }

    /// <summary>Whether the disk has a companion sector journal and must retain its original base.</summary>
    public static bool HasSnapshotJournal(string path)
    {
        var journal = Path.GetFullPath(path) + ".copper-delta";
        try
        {
            if ((File.GetAttributes(journal) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new IOException("A hardfile journal must be a regular file.");
            return true;
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    /// <summary>Open an image as a seekable, read-only stream and exclude concurrent writers.</summary>
    public static Stream OpenRead(string path)
    {
        var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (HasSnapshotJournal(source.Name))
                return new SnapshotStream(source, AmigaHardfile.Open(new(0, source.Name, readOnly: true)));
            var vhd = VhdImage.Open(source);
            if (vhd != null) return new VhdStream(source, vhd);
            source.Position = 0;
            return source;
        }
        catch { source.Dispose(); throw; }
    }

    /// <summary>Get the guest capacity and container type from a caller-owned file without changing its position.</summary>
    public static (long Capacity, bool IsVhd) Inspect(FileStream source)
    {
        var position = source.Position;
        try
        {
            var vhd = VhdImage.Open(source);
            return (vhd?.Length ?? source.Length, vhd != null);
        }
        finally { source.Position = position; }
    }

    internal sealed class SnapshotStream(FileStream lease, AmigaHardfile disk) : Stream
    {
        private long _position;
        private bool _disposed;
        public override bool CanRead => !_disposed;
        public override bool CanSeek => !_disposed;
        public override bool CanWrite => false;
        public override long Length => disk.Length;
        public override long Position
        {
            get => _position;
            set
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                ArgumentOutOfRangeException.ThrowIfNegative(value);
                _position = value;
            }
        }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var count = (int)Math.Min(buffer.Length, Math.Max(0, Length - _position));
            if (count == 0) return 0;
            disk.Read(_position, buffer[..count]);
            _position += count;
            return count;
        }
        public override long Seek(long offset, SeekOrigin origin) => Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => checked(Position + offset),
            SeekOrigin.End => checked(Length + offset),
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        };
        public override void Flush() { }
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed = true;
                try { disk.Dispose(); }
                finally { lease.Dispose(); }
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class VhdStream(FileStream source, VhdImage vhd, bool leaveOpen = false) : Stream
    {
        private long _position;
        private bool _disposed;
        public override bool CanRead => !_disposed && source.CanRead;
        public override bool CanSeek => !_disposed && source.CanSeek;
        public override bool CanWrite => !_disposed && source.CanWrite;
        public override long Length
        {
            get { ObjectDisposedException.ThrowIf(_disposed, this); return vhd.Length; }
        }
        public override long Position
        {
            get { ObjectDisposedException.ThrowIf(_disposed, this); return _position; }
            set
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                ArgumentOutOfRangeException.ThrowIfNegative(value);
                _position = value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(!CanRead, this);
            var count = (int)Math.Min(buffer.Length, Math.Max(0, Length - _position));
            if (count == 0) return 0;
            vhd.Read(source, _position, buffer[..count]);
            _position += count;
            return count;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            var start = origin switch
            {
                SeekOrigin.Begin => 0,
                SeekOrigin.Current => _position,
                SeekOrigin.End => Length,
                _ => throw new ArgumentOutOfRangeException(nameof(origin))
            };
            return Position = checked(start + offset);
        }

        public override void Flush()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (CanWrite) source.Flush(flushToDisk: true);
        }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!CanWrite) throw new NotSupportedException("The VHD stream is read-only.");
            if (_position > Length || buffer.Length > Length - _position)
                throw new IOException("Cannot write beyond the VHD's virtual capacity.");
            vhd.Write(source, _position, buffer, hook: null);
            _position += buffer.Length;
        }

        protected override void Dispose(bool disposing)
        {
            _disposed = true;
            if (disposing && !leaveOpen) source.Dispose();
            base.Dispose(disposing);
        }
    }
}
