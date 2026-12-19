/*
 * Copyright (C) 2026 Ilkka Lehtoranta
 * SPDX-License-Identifier: MIT
 */

using System;
using System.Collections.Generic;
using System.IO;

namespace CopperDisk
{
    /// <summary>Optional hardfile I/O hook for deterministic storage tests.
    /// Production hardfiles use the FileStream directly when this is absent.</summary>
    public interface IAmigaHardfileIoHook
    {
        /// <summary>Read bytes at an absolute backing-file offset.</summary>
        void Read(FileStream backing, long offset, Span<byte> destination);
        /// <summary>Write bytes at an absolute backing-file offset.</summary>
        void Write(FileStream backing, long offset, ReadOnlySpan<byte> source);
        /// <summary>Persist writes that must survive a power cut.</summary>
        void Flush(FileStream backing);
        /// <summary>False after a simulated power cut, so disposal cannot commit volatile writes.</summary>
        bool FlushOnDispose { get; }
        /// <summary>Observe an OpenDevice attempt without changing its result.</summary>
        void ObserveOpen(int unit) { }
        /// <summary>Observe a device command before it executes.</summary>
        void ObserveCommand(ushort command) { }
    }

    /// <summary>Optional explicit discard provider, also usable by deterministic
    /// fault backends. Ordinary hardfiles do not advertise discard without one.
    /// Discard may destroy a prefix before failing and must order before later I/O.</summary>
    public interface IAmigaHardfileDiscardIoHook : IAmigaHardfileIoHook
    {
        /// <summary>Whether manual discard can be sent to this backing store.</summary>
        bool SupportsDiscard { get; }
        /// <summary>Maximum 512-byte sectors in one request, greater than zero.
        /// It bounds the sum of all ranges in one UNMAP command.</summary>
        uint MaximumDiscardSectors { get; }
        /// <summary>Ranges one UNMAP command may carry (VPD B0 MAXIMUM UNMAP BLOCK
        /// DESCRIPTOR COUNT). Defaults to one; clamped to 1..4095, the most a
        /// 16-bit parameter list holds. Discard is still called once per range.</summary>
        uint MaximumDiscardDescriptors => 1;
        /// <summary>Discard an aligned byte range; no implicit shutdown flush.</summary>
        void Discard(FileStream backing, long offset, int bytes);
    }

    /// <summary>Selects RDB discovery or a partition image.</summary>
    public enum AmigaHardfileMountMode
    {
        /// <summary>Prefer RDB, otherwise synthesize a partition.</summary>
        Auto,
        /// <summary>Require a checksum-valid RDB.</summary>
        RigidDiskBlock,
        /// <summary>Use explicit partition metadata.</summary>
        Partition
    }

    /// <summary>Optional AmigaDOS environment-vector fields. Null means the
    /// CopperHDF default; geometry uses the original AmigaDOS units.</summary>
    public sealed record AmigaHardfilePartitionMetadata
    {
        /// <summary>DOS device name, for example DH0.</summary>
        public string? DeviceName { get; init; }

        /// <summary>Highest environment-vector index; defaults to 16.</summary>
        public uint? TableSize { get; init; }

        /// <summary>Logical block size in 32-bit longs.</summary>
        public uint? SizeBlockLongs { get; init; }

        /// <summary>Sector origin field.</summary>
        public uint? SectorOrigin { get; init; }

        /// <summary>Heads per cylinder.</summary>
        public uint? Surfaces { get; init; }

        /// <summary>Physical sectors per logical block.</summary>
        public uint? SectorsPerBlock { get; init; }

        /// <summary>Logical blocks per track.</summary>
        public uint? BlocksPerTrack { get; init; }

        /// <summary>Reserved blocks at the start of the partition.</summary>
        public uint? ReservedBlocks { get; init; }

        /// <summary>Preallocated blocks at the end of the partition.</summary>
        public uint? PreAllocBlocks { get; init; }

        /// <summary>Interleave environment field.</summary>
        public uint? Interleave { get; init; }

        /// <summary>First cylinder, inclusive.</summary>
        public uint? LowCylinder { get; init; }

        /// <summary>Last cylinder, inclusive.</summary>
        public uint? HighCylinder { get; init; }

        /// <summary>Filesystem buffer count.</summary>
        public uint? NumBuffers { get; init; }

        /// <summary>Exec memory flags for filesystem buffers.</summary>
        public uint? BufferMemoryType { get; init; }

        /// <summary>Maximum requested transfer size in bytes.</summary>
        public uint? MaxTransfer { get; init; }

        /// <summary>Filesystem transfer-address mask.</summary>
        public uint? Mask { get; init; }

        /// <summary>Signed boot priority.</summary>
        public int? BootPriority { get; init; }

        /// <summary>Filesystem identifier; defaults to DOS\0 (OFS).</summary>
        public uint? DosType { get; init; }
    }

    /// <summary>Startup configuration for one file-backed CopperHDF unit.</summary>
    public sealed class AmigaHardfileConfiguration
    {
        /// <summary>Configure a unit; creation applies only to a missing file.</summary>
        public AmigaHardfileConfiguration(
            int unit,
            string path,
            bool readOnly = false,
            long createSizeBytes = 0,
            AmigaHardfileMountMode mountMode = AmigaHardfileMountMode.Auto,
            AmigaHardfilePartitionMetadata? partition = null)
        {
            if (unit < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(unit), unit, "Hardfile unit cannot be negative.");
            }

            if (!Enum.IsDefined(mountMode)) throw new ArgumentOutOfRangeException(nameof(mountMode));
            if (createSizeBytes < 0 || createSizeBytes % 512 != 0) throw new ArgumentOutOfRangeException(nameof(createSizeBytes));
            Unit = unit;
            Path = string.IsNullOrWhiteSpace(path)
                ? throw new ArgumentException("A hardfile path is required.", nameof(path))
                : path;
            ReadOnly = readOnly;
            CreateSizeBytes = createSizeBytes;
            MountMode = mountMode;
            Partition = partition;
        }

        /// <summary>Nonnegative device unit number.</summary>
        public int Unit { get; }

        /// <summary>Backing-file path.</summary>
        public string Path { get; }

        /// <summary>Reject all guest writes when true.</summary>
        public bool ReadOnly { get; }

        /// <summary>Missing-file creation size in bytes, or zero to require an existing file.</summary>
        public long CreateSizeBytes { get; }

        /// <summary>Enable host sparse storage and manual discard. Null enables new files only.</summary>
        public bool? SparseStorage { get; init; }

        /// <summary>RDB/partition discovery mode.</summary>
        public AmigaHardfileMountMode MountMode { get; }

        /// <summary>Optional synthetic-partition environment overrides.</summary>
        public AmigaHardfilePartitionMetadata? Partition { get; }

        /// <summary>Optional sector-level I/O hook for fault injection and tracing.</summary>
        public IAmigaHardfileIoHook? IoHook { get; init; }

        /// <summary>Expose a boot/mount node to expansion.library; manual mounts can leave this false.</summary>
        public bool ExposeBootNode { get; init; } = true;

        /// <summary>Private content-addressed storage for a generated disk that is
        /// rebuilt between runs. Leave unset for user-mounted hardfiles.</summary>
        public string? StateBaseDirectory { get; init; }

        // Set only by the mounted owner. Restoring borrows the active handle,
        // never opens a startup path or evaluates a partially written live RDB.
        internal bool ResumeMounted { get; init; }
        internal bool IsolatedBase { get; init; }
    }

    internal sealed partial class AmigaHardfile : IDisposable
    {
        public const int SectorSize = 512;
        private sealed class Backing(FileStream stream, VhdImage? vhd)
        {
            internal readonly FileStream Stream = stream;
            internal readonly VhdImage? Vhd = vhd;
            internal int References = 1;
            internal SectorJournal? Journal;
        }
        private readonly Backing _backing;
        private readonly IAmigaHardfileIoHook? _ioHook;
        private bool _sparseDiscard;
        private FileStream _stream => _backing.Stream;
        private bool _disposed;

        private AmigaHardfile(
            int unit,
            string path,
            bool readOnly,
            AmigaHardfileMountMode mountMode,
            AmigaHardfilePartitionMetadata? partition,
            Backing backing,
            IAmigaHardfileIoHook? ioHook,
            bool exposeBootNode)
        {
            Unit = unit;
            Path = path;
            ReadOnly = readOnly;
            MountMode = mountMode;
            Partition = partition;
            _backing = backing;
            _ioHook = ioHook;
            ExposeBootNode = exposeBootNode;
        }

        public int Unit { get; }
        internal IAmigaHardfileIoHook? IoHook => _ioHook;
        public bool ExposeBootNode { get; }

        public string Path { get; }

        public bool ReadOnly { get; }

        public AmigaHardfileMountMode MountMode { get; }

        public AmigaHardfilePartitionMetadata? Partition { get; }

        public long Length => _archivedBase?.Length ?? _backing.Vhd?.Length ?? _stream.Length;

        public long SectorCount => Length / SectorSize;

        // The synchronous controller validates the whole request before borrowing
        // the raw stream. VHD mapping and I/O hooks require the sector APIs.
        internal FileStream? RawTransferStream => !HasOverlay && _backing.Vhd is null && _ioHook is null ? _stream : null;

        internal bool SupportsDiscard => !ReadOnly && _backing.Vhd is null && (_ioHook is null ? _sparseDiscard : _ioHook is IAmigaHardfileDiscardIoHook
            { SupportsDiscard: true, MaximumDiscardSectors: > 0 });
        internal uint MaximumDiscardSectors => SupportsDiscard
            ? _ioHook is IAmigaHardfileDiscardIoHook hook ? Math.Min(hook.MaximumDiscardSectors, int.MaxValue / SectorSize) : 4096u : 0;
        internal uint MaximumDiscardDescriptors => SupportsDiscard
            ? _ioHook is IAmigaHardfileDiscardIoHook hook ? Math.Clamp(hook.MaximumDiscardDescriptors, 1u, 4095u) : 1u : 0;

        internal void Discard(long byteOffset, int bytes)
        {
            if (ReadOnly) throw new UnauthorizedAccessException("The hardfile is read-only.");
            ValidateRange(byteOffset, bytes);
            if (!SupportsDiscard || byteOffset % SectorSize != 0 || bytes <= 0 || bytes % SectorSize != 0 ||
                bytes / SectorSize > MaximumDiscardSectors) throw new ArgumentOutOfRangeException(nameof(bytes));
            if (HasOverlay)
            {
                Span<byte> zero = stackalloc byte[SectorSize];
                zero.Clear();
                for (var i = 0; i < bytes; i += SectorSize) WriteOverlay(byteOffset + i, zero);
                return;
            }
            if (_ioHook is IAmigaHardfileDiscardIoHook hook) hook.Discard(_stream, byteOffset, bytes);
            else AmigaSparseFile.Discard(_stream, byteOffset, bytes);
        }

        public bool HasRigidDiskBlock => AmigaRigidDiskBlock.TryFind(this, out _);

        public static AmigaHardfile Open(AmigaHardfileConfiguration configuration)
            => Open(configuration, privateMedia: false, null);

        internal static AmigaHardfile Open(AmigaHardfileConfiguration configuration, bool privateMedia, DetachedDisk? previous)
        {
            ArgumentNullException.ThrowIfNull(configuration);
            if (configuration.ResumeMounted)
                throw new InvalidDataException("A currently mounted hardfile is required to resume.");
            var fullPath = System.IO.Path.GetFullPath(configuration.Path);
            var creating = !File.Exists(fullPath);
            if (creating && previous != null)
                throw new FileNotFoundException("The private hardfile base is missing.", fullPath);
            if (creating)
            {
                if (configuration.CreateSizeBytes <= 0)
                {
                    throw new FileNotFoundException("Hardfile image was not found.", fullPath);
                }

                CreateBlank(fullPath, configuration.CreateSizeBytes, configuration.SparseStorage ?? true);
            }

            // Keep the configured lease across stopped machine replacement.
            // Private media route guest writes through their in-memory sectors.
            var access = configuration.ReadOnly || configuration.IsolatedBase ? FileAccess.Read : FileAccess.ReadWrite;
            var sharing = configuration.ReadOnly ? FileShare.ReadWrite : FileShare.Read;
            var stream = new FileStream(fullPath, FileMode.Open, access, sharing);
            VhdImage? vhd;
            try
            {
                vhd = VhdImage.Open(stream);
                if (vhd is null && stream.Length % SectorSize != 0)
                    throw new InvalidDataException($"Hardfile '{fullPath}' size must be a multiple of {SectorSize} bytes.");
            }
            catch { stream.Dispose(); throw; }

            var hardfile = new AmigaHardfile(
                configuration.Unit,
                fullPath,
                configuration.ReadOnly,
                configuration.MountMode,
                configuration.Partition,
                new Backing(stream, vhd), configuration.IoHook, configuration.ExposeBootNode);
            try
            {
                hardfile.StateBaseDirectory = configuration.StateBaseDirectory;
                hardfile._isolatedBase = configuration.IsolatedBase;
                if (configuration.IsolatedBase) hardfile.ForkSnapshot();
                else hardfile.OpenExistingJournal();
                if (privateMedia) hardfile.AttachPrivateMedium(previous);
                hardfile._sparseDiscard = vhd is null && !configuration.ReadOnly && configuration.IoHook is null &&
                    (configuration.SparseStorage ?? creating) && (privateMedia || AmigaSparseFile.TryEnable(stream));
                if (configuration.MountMode == AmigaHardfileMountMode.RigidDiskBlock && !hardfile.HasRigidDiskBlock)
                    throw new InvalidDataException($"Hardfile '{fullPath}' was configured for RDB mounting but no valid RDB was found.");
                return hardfile;
            }
            catch { hardfile.Dispose(); throw; }
        }

        /// <summary>Prepare a replacement mount while the current owner is stopped.
        /// The caller must never execute both owners concurrently. Disposing a
        /// failed candidate leaves this mount and its exclusive write handle intact.</summary>
        public AmigaHardfile PrepareReplacement(AmigaHardfileConfiguration configuration)
            => PrepareReplacement(configuration, retainPrivateState: true);

        // A cold reconfiguration opens the live journal. Only a remount
        // inside the same restored machine inherits its private disk.
        internal AmigaHardfile PrepareReplacement(AmigaHardfileConfiguration configuration, bool retainPrivateState)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!MatchesPath(System.IO.Path.GetFullPath(configuration.Path)))
                throw new ArgumentException("Replacement must refer to the same backing file.", nameof(configuration));
            Flush();
            if (!configuration.ReadOnly && !_stream.CanWrite && !configuration.ResumeMounted &&
                !(retainPrivateState && IsPrivate)) return Open(configuration);
            System.Threading.Interlocked.Increment(ref _backing.References);
            var replacement = new AmigaHardfile(configuration.Unit, Path, configuration.ReadOnly,
                configuration.MountMode, configuration.Partition, _backing, configuration.IoHook,
                configuration.ExposeBootNode);
            try
            {
                replacement.StateBaseDirectory = configuration.StateBaseDirectory;
                replacement._isolatedBase = _isolatedBase;
                if (retainPrivateState)
                {
                    replacement._privateSectors = _privateSectors;
                    if (_archivedBase is { } archive)
                        replacement._archivedBase = archive.PrepareReplacement(new(Unit, archive.Path, readOnly: true));
                }
                replacement._sparseDiscard = _backing.Vhd is null && !configuration.ReadOnly && configuration.IoHook is null &&
                    (configuration.SparseStorage ?? _sparseDiscard) &&
                    (_sparseDiscard || replacement.IsPrivate || AmigaSparseFile.TryEnable(_stream));
                if (!configuration.ResumeMounted && configuration.MountMode == AmigaHardfileMountMode.RigidDiskBlock && !replacement.HasRigidDiskBlock)
                    throw new InvalidDataException($"Hardfile '{Path}' has no valid RDB.");
                return replacement;
            }
            catch { replacement.Dispose(); throw; }
        }

        public static void CreateBlank(string path, long sizeBytes, bool sparseStorage = true)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("A hardfile path is required.", nameof(path));
            }

            if (sizeBytes <= 0 || sizeBytes % SectorSize != 0)
            {
                throw new ArgumentOutOfRangeException(nameof(sizeBytes), sizeBytes, $"Hardfile size must be a positive multiple of {SectorSize} bytes.");
            }
            if (VhdImage.HasVhdExtension(path))
                throw new NotSupportedException("Automatic blank disk creation uses raw HDF. Use Hard Disk Setup to create a dynamic VHD before mounting it.");

            var directory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path));
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            if (sparseStorage) AmigaSparseFile.TryEnable(stream);
            stream.SetLength(sizeBytes);
        }

        public IReadOnlyList<AmigaHardfilePartition> GetMountablePartitions()
        {
            if (MountMode != AmigaHardfileMountMode.Partition &&
                AmigaRigidDiskBlock.TryFind(this, out var rdb))
            {
                return rdb.Partitions;
            }

            if (MountMode == AmigaHardfileMountMode.RigidDiskBlock)
            {
                throw new InvalidDataException($"Hardfile '{Path}' was configured for RDB mounting but no valid RDB was found.");
            }

            return new[]
            {
                AmigaHardfilePartition.CreateSynthetic(this, 0)
            };
        }

        public IReadOnlyList<AmigaRdbFileSystem> GetRigidDiskBlockFileSystems()
        {
            if (MountMode == AmigaHardfileMountMode.Partition)
            {
                return Array.Empty<AmigaRdbFileSystem>();
            }

            return AmigaRigidDiskBlock.TryFind(this, out var rdb)
                ? rdb.FileSystems
                : Array.Empty<AmigaRdbFileSystem>();
        }

        public void Read(long byteOffset, Span<byte> destination)
        {
            ValidateRange(byteOffset, destination.Length);
            if (HasOverlay) ReadOverlay(byteOffset, destination);
            else ReadBase(byteOffset, destination);
        }

        private void ReadBase(long byteOffset, Span<byte> destination)
        {
            if (_archivedBase is { } archive)
            {
                archive.Read(byteOffset, destination);
                return;
            }
            if (_backing.Vhd is { } vhd)
            {
                vhd.Read(_stream, byteOffset, destination, _ioHook);
                return;
            }
            if (_ioHook is not null)
            {
                _ioHook.Read(_stream, byteOffset, destination);
                return;
            }
            _stream.Position = byteOffset;
            var total = 0;
            while (total < destination.Length)
            {
                var read = _stream.Read(destination[total..]);
                if (read == 0)
                {
                    throw new EndOfStreamException($"Could not read {destination.Length} bytes from hardfile '{Path}'.");
                }

                total += read;
            }
        }

        public void Write(long byteOffset, ReadOnlySpan<byte> source)
        {
            if (ReadOnly)
            {
                throw new UnauthorizedAccessException($"Hardfile '{Path}' is read-only.");
            }

            ValidateRange(byteOffset, source.Length);
            if (HasOverlay)
            {
                WriteOverlay(byteOffset, source);
                return;
            }
            if (_backing.Vhd is { } vhd)
            {
                vhd.Write(_stream, byteOffset, source, _ioHook);
                return;
            }
            if (_ioHook is not null)
            {
                _ioHook.Write(_stream, byteOffset, source);
                return;
            }
            _stream.Position = byteOffset;
            _stream.Write(source);
        }

        public byte[] ReadBlock(int block)
        {
            if (block < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(block));
            }

            var data = new byte[SectorSize];
            Read((long)block * SectorSize, data);
            return data;
        }

        public byte[] ReadBytes(long byteOffset, int byteCount)
        {
            var data = new byte[byteCount];
            Read(byteOffset, data);
            return data;
        }

        public void Flush()
        {
            if (_privateSectors is not null) return;
            if (_backing.Journal is { } journal) { journal.Flush(); return; }
            if (_ioHook is not null) _ioHook.Flush(_stream);
            else _stream.Flush(flushToDisk: true);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { if (!ReadOnly && (_ioHook?.FlushOnDispose ?? true)) Flush(); }
            finally
            {
                _archivedBase?.Dispose();
                if (System.Threading.Interlocked.Decrement(ref _backing.References) == 0)
                {
                    try { _backing.Journal?.Dispose(); }
                    finally { _stream.Dispose(); }
                }
            }
        }

        private void ValidateRange(long byteOffset, int byteCount)
        {
            if (byteOffset < 0 || byteCount < 0 || byteOffset > Length || byteCount > Length - byteOffset)
            {
                throw new ArgumentOutOfRangeException(nameof(byteOffset), byteOffset, "Hardfile access is outside the image bounds.");
            }
        }
    }

    internal readonly struct AmigaDosEnvec
    {
        public const int LongCount = 17;
        public const uint DosTypeOfs = 0x444F_5300;
        private readonly uint[] _values;

        public AmigaDosEnvec(IReadOnlyList<uint> values)
        {
            ArgumentNullException.ThrowIfNull(values);
            if (values.Count < LongCount)
            {
                throw new ArgumentException($"A DOS environment vector must contain at least {LongCount} longs.", nameof(values));
            }

            _values = new uint[LongCount];
            for (var i = 0; i < _values.Length; i++)
            {
                _values[i] = values[i];
            }
        }

        public uint this[int index] => _values[index];

        public int BootPriority => unchecked((int)_values[15]);

        public uint DosType => _values[16];

        public uint[] ToArray()
        {
            var copy = new uint[LongCount];
            Array.Copy(_values, copy, copy.Length);
            return copy;
        }

        public static AmigaDosEnvec CreateSynthetic(AmigaHardfile hardfile, int partitionIndex)
        {
            ArgumentNullException.ThrowIfNull(hardfile);
            var metadata = hardfile.Partition;
            var surfaces = Math.Max(1u, metadata?.Surfaces ?? 1u);
            var sectorsPerBlock = Math.Max(1u, metadata?.SectorsPerBlock ?? 1u);
            var blocksPerTrack = Math.Max(1u, metadata?.BlocksPerTrack ?? 32u);
            var lowCylinder = metadata?.LowCylinder ?? 0u;
            var logicalBlocks = Math.Max(1u, (uint)Math.Min(uint.MaxValue, hardfile.SectorCount / sectorsPerBlock));
            var blocksPerCylinder = Math.Max(1u, surfaces * blocksPerTrack);
            var computedCylinders = Math.Max(1u, (logicalBlocks + blocksPerCylinder - 1u) / blocksPerCylinder);
            var highCylinder = metadata?.HighCylinder ?? (lowCylinder + computedCylinders - 1u);
            var bootPriority = metadata?.BootPriority ?? (partitionIndex == 0 ? 0 : -5);

            return new AmigaDosEnvec(new[]
            {
                metadata?.TableSize ?? 16u,
                metadata?.SizeBlockLongs ?? (uint)(AmigaHardfile.SectorSize / 4),
                metadata?.SectorOrigin ?? 0u,
                surfaces,
                sectorsPerBlock,
                blocksPerTrack,
                metadata?.ReservedBlocks ?? 2u,
                metadata?.PreAllocBlocks ?? 0u,
                metadata?.Interleave ?? 0u,
                lowCylinder,
                highCylinder,
                metadata?.NumBuffers ?? 30u,
                metadata?.BufferMemoryType ?? 0x0000_0001u,
                metadata?.MaxTransfer ?? 0x0020_0000u,
                metadata?.Mask ?? 0x7FFF_FFFEu,
                unchecked((uint)bootPriority),
                metadata?.DosType ?? DosTypeOfs
            });
        }
    }

    internal sealed class AmigaHardfilePartition
    {
        public AmigaHardfilePartition(
            int unit,
            string deviceName,
            AmigaDosEnvec environment,
            bool bootable,
            bool fromRigidDiskBlock,
            uint? sourceBlock)
        {
            Unit = unit;
            DeviceName = string.IsNullOrWhiteSpace(deviceName) ? "DH0" : deviceName.Trim();
            Environment = environment;
            Bootable = bootable;
            FromRigidDiskBlock = fromRigidDiskBlock;
            SourceBlock = sourceBlock;
        }

        public int Unit { get; }

        public string DeviceName { get; }

        public AmigaDosEnvec Environment { get; }

        public bool Bootable { get; }

        public bool FromRigidDiskBlock { get; }

        public uint? SourceBlock { get; }

        public int BootPriority => Bootable ? Environment.BootPriority : -128;

        public static AmigaHardfilePartition CreateSynthetic(AmigaHardfile hardfile, int partitionIndex)
        {
            var name = hardfile.Partition?.DeviceName;
            if (string.IsNullOrWhiteSpace(name))
            {
                name = "DH" + Math.Min(partitionIndex, 9).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            return new AmigaHardfilePartition(
                hardfile.Unit,
                name,
                AmigaDosEnvec.CreateSynthetic(hardfile, partitionIndex),
                bootable: true,
                fromRigidDiskBlock: false,
                sourceBlock: null);
        }
    }

    internal sealed class AmigaRdbFileSystem
    {
        public AmigaRdbFileSystem(
            uint block,
            uint dosType,
            uint version,
            uint patchFlags,
            uint nodeType,
            uint task,
            uint lockValue,
            uint handler,
            uint stackSize,
            int priority,
            uint startup,
            uint globalVec,
            byte[] loadSegData)
        {
            Block = block;
            DosType = dosType;
            Version = version;
            PatchFlags = patchFlags;
            NodeType = nodeType;
            Task = task;
            Lock = lockValue;
            Handler = handler;
            StackSize = stackSize;
            Priority = priority;
            Startup = startup;
            GlobalVec = globalVec;
            LoadSegData = loadSegData ?? Array.Empty<byte>();
        }

        public uint Block { get; }

        public uint DosType { get; }

        public uint Version { get; }

        public uint PatchFlags { get; }

        public uint NodeType { get; }

        public uint Task { get; }

        public uint Lock { get; }

        public uint Handler { get; }

        public uint StackSize { get; }

        public int Priority { get; }

        public uint Startup { get; }

        public uint GlobalVec { get; }

        public byte[] LoadSegData { get; }
    }

    internal sealed class AmigaRigidDiskBlock
    {
        private const int ScanBlocks = 16;
        private const int MaxListBlocks = 128;
        private const uint NullBlock = 0xFFFF_FFFFu;
        private const uint RdbMagic = 0x5244_534Bu;
        private const uint PartMagic = 0x5041_5254u;
        private const uint FshdMagic = 0x4653_4844u;
        private const uint LsegMagic = 0x4C53_4547u;
        private const uint PartitionFlagBootable = 1u << 0;
        private const uint PartitionFlagNoMount = 1u << 1;

        private AmigaRigidDiskBlock(
            uint block,
            uint blockBytes,
            uint partitionListBlock,
            uint fileSystemHeaderListBlock,
            IReadOnlyList<AmigaHardfilePartition> partitions,
            IReadOnlyList<AmigaRdbFileSystem> fileSystems)
        {
            Block = block;
            BlockBytes = blockBytes;
            PartitionListBlock = partitionListBlock;
            FileSystemHeaderListBlock = fileSystemHeaderListBlock;
            Partitions = partitions;
            FileSystems = fileSystems;
        }

        public uint Block { get; }

        public uint BlockBytes { get; }

        public uint PartitionListBlock { get; }

        public uint FileSystemHeaderListBlock { get; }

        public IReadOnlyList<AmigaHardfilePartition> Partitions { get; }

        public IReadOnlyList<AmigaRdbFileSystem> FileSystems { get; }

        public static bool TryFind(AmigaHardfile hardfile, out AmigaRigidDiskBlock rdb)
        {
            ArgumentNullException.ThrowIfNull(hardfile);
            var scanSectors = (int)Math.Min(ScanBlocks, hardfile.SectorCount);
            for (var sector = 0; sector < scanSectors; sector++)
            {
                var probe = hardfile.ReadBlock(sector);
                if (ReadUInt32(probe, 0x00, "RDB id") != RdbMagic)
                {
                    continue;
                }

                var blockBytes = ReadUInt32(probe, 0x10, "RDB block bytes");
                if (blockBytes < AmigaHardfile.SectorSize ||
                    blockBytes > 65536 ||
                    (blockBytes % AmigaHardfile.SectorSize) != 0)
                {
                    continue;
                }

                var byteOffset = (long)sector * AmigaHardfile.SectorSize;
                if ((byteOffset % blockBytes) != 0)
                {
                    continue;
                }

                if (!TryReadRdbBlockAtOffset(hardfile, byteOffset, (int)blockBytes, out var data) ||
                    !HasValidChecksum(data))
                {
                    continue;
                }

                var block = checked((uint)(byteOffset / blockBytes));
                var partitionList = ReadUInt32(data, 0x1C, "RDB partition list block");
                var fileSystemList = ReadUInt32(data, 0x20, "RDB file system list block");
                var partitions = ReadPartitions(hardfile, blockBytes, partitionList);
                var fileSystems = ReadFileSystems(hardfile, blockBytes, fileSystemList);
                rdb = new AmigaRigidDiskBlock(block, blockBytes, partitionList, fileSystemList, partitions, fileSystems);
                return true;
            }

            rdb = null!;
            return false;
        }

        public static IReadOnlyList<uint> FindPartitionBlocks(AmigaHardfile hardfile)
        {
            if (!TryFind(hardfile, out var rdb))
            {
                return Array.Empty<uint>();
            }

            var blocks = new List<uint>();
            var block = rdb.PartitionListBlock;
            var seen = new HashSet<uint>();
            for (var guard = 0; block != NullBlock && guard < MaxListBlocks && seen.Add(block); guard++)
            {
                if (!TryReadRdbBlock(hardfile, block, rdb.BlockBytes, out var data) ||
                    ReadUInt32(data, 0x00, "PART id") != PartMagic ||
                    !HasValidChecksum(data))
                {
                    break;
                }

                blocks.Add(block);
                block = ReadUInt32(data, 0x10, "PART next block");
            }

            return blocks;
        }

        private static IReadOnlyList<AmigaHardfilePartition> ReadPartitions(AmigaHardfile hardfile, uint blockBytes, uint firstBlock)
        {
            var partitions = new List<AmigaHardfilePartition>();
            var block = firstBlock;
            var seen = new HashSet<uint>();
            for (var guard = 0; block != NullBlock && guard < MaxListBlocks && seen.Add(block); guard++)
            {
                if (!TryReadRdbBlock(hardfile, block, blockBytes, out var data) ||
                    ReadUInt32(data, 0x00, "PART id") != PartMagic ||
                    !HasValidChecksum(data))
                {
                    break;
                }

                var flags = ReadUInt32(data, 0x14, "PART flags");
                if ((flags & PartitionFlagNoMount) == 0)
                {
                    var environment = ReadEnvironment(data, 0x80);
                    var name = ReadBstr(data, 0x24, 32);
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        name = "DH" + Math.Min(partitions.Count, 9).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    }

                    partitions.Add(new AmigaHardfilePartition(
                        hardfile.Unit,
                        name,
                        environment,
                        (flags & PartitionFlagBootable) != 0,
                        fromRigidDiskBlock: true,
                        sourceBlock: block));
                }

                block = ReadUInt32(data, 0x10, "PART next block");
            }

            return partitions;
        }

        private static IReadOnlyList<AmigaRdbFileSystem> ReadFileSystems(AmigaHardfile hardfile, uint blockBytes, uint firstBlock)
        {
            var fileSystems = new List<AmigaRdbFileSystem>();
            var block = firstBlock;
            var seen = new HashSet<uint>();
            for (var guard = 0; block != NullBlock && guard < MaxListBlocks && seen.Add(block); guard++)
            {
                if (!TryReadRdbBlock(hardfile, block, blockBytes, out var data) ||
                    ReadUInt32(data, 0x00, "FSHD id") != FshdMagic ||
                    !HasValidChecksum(data))
                {
                    break;
                }

                if (TryReadLoadSegData(hardfile, blockBytes, ReadUInt32(data, 0x48, "FSHD seglist block"), out var loadData))
                {
                    fileSystems.Add(new AmigaRdbFileSystem(
                        block,
                        ReadUInt32(data, 0x20, "FSHD DosType"),
                        ReadUInt32(data, 0x24, "FSHD Version"),
                        ReadUInt32(data, 0x28, "FSHD PatchFlags"),
                        ReadUInt32(data, 0x2C, "FSHD Type"),
                        ReadUInt32(data, 0x30, "FSHD Task"),
                        ReadUInt32(data, 0x34, "FSHD Lock"),
                        ReadUInt32(data, 0x38, "FSHD Handler"),
                        ReadUInt32(data, 0x3C, "FSHD StackSize"),
                        unchecked((int)ReadUInt32(data, 0x40, "FSHD Priority")),
                        ReadUInt32(data, 0x44, "FSHD Startup"),
                        ReadUInt32(data, 0x4C, "FSHD GlobalVec"),
                        loadData));
                }

                block = ReadUInt32(data, 0x10, "FSHD next block");
            }

            return fileSystems;
        }

        private static bool TryReadLoadSegData(AmigaHardfile hardfile, uint blockBytes, uint firstBlock, out byte[] loadData)
        {
            if (firstBlock == NullBlock)
            {
                loadData = Array.Empty<byte>();
                return true;
            }

            var result = new List<byte>();
            var block = firstBlock;
            var seen = new HashSet<uint>();
            for (var guard = 0; block != NullBlock && guard < MaxListBlocks && seen.Add(block); guard++)
            {
                if (!TryReadRdbBlock(hardfile, block, blockBytes, out var data) ||
                    ReadUInt32(data, 0x00, "LSEG id") != LsegMagic ||
                    !HasValidChecksum(data))
                {
                    loadData = Array.Empty<byte>();
                    return false;
                }

                var summedLongs = ReadUInt32(data, 0x04, "LSEG summed longs");
                if (summedLongs < 5)
                {
                    loadData = Array.Empty<byte>();
                    return false;
                }

                var byteCount = checked((int)(summedLongs - 5u) * 4);
                result.AddRange(data.AsSpan(0x14, byteCount).ToArray());
                block = ReadUInt32(data, 0x10, "LSEG next block");
            }

            loadData = result.ToArray();
            return block == NullBlock;
        }

        private static AmigaDosEnvec ReadEnvironment(ReadOnlySpan<byte> data, int offset)
        {
            var values = new uint[AmigaDosEnvec.LongCount];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = ReadUInt32(data, offset + i * 4, "PART environment");
            }

            return new AmigaDosEnvec(values);
        }

        private static bool TryReadRdbBlock(AmigaHardfile hardfile, uint block, uint blockBytes, out byte[] data)
        {
            if (block == NullBlock)
            {
                data = Array.Empty<byte>();
                return false;
            }

            var byteOffset = (ulong)block * blockBytes;
            if (byteOffset > long.MaxValue ||
                byteOffset + blockBytes > (ulong)hardfile.Length)
            {
                data = Array.Empty<byte>();
                return false;
            }

            return TryReadRdbBlockAtOffset(hardfile, (long)byteOffset, checked((int)blockBytes), out data);
        }

        private static bool TryReadRdbBlockAtOffset(AmigaHardfile hardfile, long byteOffset, int blockBytes, out byte[] data)
        {
            if (byteOffset < 0 || byteOffset + blockBytes > hardfile.Length)
            {
                data = Array.Empty<byte>();
                return false;
            }

            data = hardfile.ReadBytes(byteOffset, blockBytes);
            return true;
        }

        private static bool HasValidChecksum(ReadOnlySpan<byte> data)
        {
            var summedLongs = ReadUInt32(data, 0x04, "RDB summed longs");
            if (summedLongs < 5 || summedLongs > data.Length / 4)
            {
                return false;
            }

            var sum = 0u;
            for (var i = 0; i < summedLongs; i++)
            {
                unchecked
                {
                    sum += ReadUInt32(data, i * 4, "RDB checksum long");
                }
            }

            return sum == 0;
        }

        private static string ReadBstr(ReadOnlySpan<byte> data, int offset, int maximumBytes)
        {
            if (offset < 0 || offset >= data.Length || maximumBytes <= 1)
            {
                return string.Empty;
            }

            var length = Math.Min(data[offset], Math.Min(maximumBytes - 1, data.Length - offset - 1));
            Span<char> chars = stackalloc char[length];
            for (var i = 0; i < length; i++)
            {
                chars[i] = (char)data[offset + 1 + i];
            }

            return new string(chars);
        }

        private static uint ReadUInt32(ReadOnlySpan<byte> data, int offset, string fieldName)
            => BigEndian.ReadUInt32(data, offset, fieldName);
    }
}
