// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal sealed partial class CopperScreenLightweightSession
{
    internal string StateKey { get; }
    private readonly CopperScreenLaunchMedia? _floppyGame;
    private bool _privateState;
    private readonly CopperScreenFloppyHistory.Mount?[] _adfMounts = new CopperScreenFloppyHistory.Mount?[4];
    private string? _slotDirectory;

    internal void ExportDisk(int drive, string destination, byte[] bytes, bool overwrite, string? slots)
    {
        // The user can also choose a different disk in this set or an earlier
        // location after a move. A private branch can only create new files.
        if (_privateState)
        {
            if (overwrite && File.Exists(destination))
                throw new IOException("A restored slot is running. Export to a new ADF to keep the newer disk intact.");
            overwrite = false;
        }
        if (overwrite && _diskPaths[drive] is { } source &&
            Path.GetFullPath(source).Equals(destination, OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            if (!CopperScreenFloppyHistory.Mount.IsLooseAdf(source))
                throw new IOException("Export to a new ADF to keep the mounted image intact.");
            if (_adfMounts[drive] is { } mount && (slots ?? _slotDirectory) is { } directory)
            {
                _adfMounts[drive] = CopperScreenFloppyHistory.Publish(directory, destination, mount, bytes);
                return;
            }
        }
        CopperScreenAtomicFile.Write(destination, bytes, overwrite);
    }

    private static string MakeStateKey(string profile, string title)
    {
        if (Path.IsPathFullyQualified(title)) title = CopperScreenGameLibrary.Canonical(title);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(profile + "\n" + title)));
    }

    // A selector identifies a disk in the launcher's ordered set. The separate
    // content digest also protects against replacement at the same path. Neither
    // a file name nor an archive member name is ever accepted from a state file.
    private byte[] DiskSelector(string path)
        => CopperScreenGameLibrary.PathDigest(_floppyGame?.IdentityFor(path) ?? path);

    private const int HashSize = SHA256.HashSizeInBytes;
    private const int DiskRecordSize = 2 * HashSize;

    private void WriteDiskRecord(int drive, Span<byte> record, string directory, byte[]? workspaceBase)
    {
        if (drive == 0 && workspaceBase != null)
        {
            SHA256.HashData(workspaceBase, record[..HashSize]);
            return;
        }
        if (_diskPaths[drive] is not { Length: > 0 } path) return;
        var mount = _adfMounts[drive] ?? throw new InvalidDataException($"Missing disk identity in DF{drive}.");
        mount.VerifyHead(path);
        CopperScreenFloppyHistory.VerifyOriginal(directory, path, mount);
        mount.Original.CopyTo(record);
        mount.Selector.CopyTo(record[HashSize..]);
    }

    private LightweightA500Machine.StateDisk? ResolveDisk(int drive, ReadOnlySpan<byte> record,
        string directory, byte[]? workspaceBase,
        string?[] paths, CopperScreenFloppyHistory.Mount?[] mounts)
    {
        var expected = record[..HashSize];
        if (drive == 0 && workspaceBase != null)
        {
            if (!SHA256.HashData(workspaceBase).AsSpan().SequenceEqual(expected))
                throw new InvalidDataException("The CopperOS system disk has changed.");
            return null;
        }
        var selector = record[HashSize..];
        var path = paths[drive];
        var mount = mounts[drive];
        LightweightFloppyImage? replacement = null;
        var empty = !record.ContainsAnyExcept((byte)0);
        if (path == null && empty) return null;
        if (mount == null || !mount.Selector.AsSpan().SequenceEqual(selector))
        {
            // Previous must also be able to restore the outgoing drive.
            var game = _floppyGame;
            if (game == null || (path != null && !game.Items.Any(x => CopperScreenGameLibrary.SamePath(x, path))))
                throw new InvalidDataException($"Reinsert the saved disk in DF{drive} or reopen the complete game set.");
            if (empty)
            {
                mounts[drive] = null;
                paths[drive] = null;
                return new LightweightA500Machine.StateDisk(null);
            }
            string? approved = null;
            var labels = game.OriginalItems ?? game.Items;
            for (var i = 0; i < labels.Length; i++)
            {
                if (!CopperScreenGameLibrary.PathDigest(labels[i]).AsSpan().SequenceEqual(selector)) continue;
                approved = game.Items[i];
                break;
            }
            if (approved == null) throw new InvalidDataException($"The game set lacks the saved disk for DF{drive}.");
            var disk = CopperScreenDiskImageArchive.LoadDiskImage(approved);
            if (disk.RequiresHighDensityDrive && _driveTypes[drive] != LightweightFloppyDriveType.HighDensity)
                throw new InvalidDataException($"DF{drive} requires an HD drive.");
            mount = mounts[drive] = CopperScreenFloppyHistory.Mount.Attach(disk, selector.ToArray());
            path = paths[drive] = approved;
            replacement = disk.Image;
        }
        if (path == null) throw new InvalidDataException($"Missing disk identity in DF{drive}.");
        if (!mount.Original.AsSpan().SequenceEqual(expected))
        {
            if (!CopperScreenFloppyHistory.Mount.IsLooseAdf(path))
                throw new InvalidDataException($"The image in DF{drive} has changed.");
            replacement = CopperScreenFloppyHistory.Resolve(directory, path, mount, expected);
            mounts[drive] = mount with { Original = expected.ToArray() };
        }
        // SaveSlot verifies the outgoing media just before exchanging sessions.
        return replacement == null ? null : new LightweightA500Machine.StateDisk(replacement);
    }

    internal void SaveSlot(string path) => WriteSlot(path, beforePublish: null);

    private void WriteSlot(string path, Action? beforePublish)
    {
        if (IsDiskSwapPending) throw new InvalidOperationException("Wait for disk insertion to finish.");
        // Preserve the host weave as well as native video buffers. The other
        // interlace field may no longer be present in either hardware buffer.
        using var presentation = new MemoryStream();
        using var writer = new BinaryWriter(presentation, Encoding.UTF8, leaveOpen: true);
        writer.Write(2);
        writer.Write(_nativeWidth);
        writer.Write(_nativeHeight);
        writer.Write(_mouseButtons);
        writer.Write(_joystick0);
        writer.Write(_joystick1);
        writer.Write(_fireFrames);
        writer.Write(_haveFrame);
        writer.Write(IsInterlaced);
        writer.Write(CompletedInterlaceField);
        if (_adaptiveCpuClock is null) writer.Write(0);
        else _adaptiveCpuClock.Capture().Write(writer);
        var workspaceBase = _workspace?.SnapshotBase(create: true);
        var disks = new byte[_machine.FloppyDriveCount * DiskRecordSize];
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        for (var drive = 0; drive < _machine.FloppyDriveCount; drive++)
            WriteDiskRecord(drive, disks.AsSpan(drive * DiskRecordSize, DiskRecordSize), directory, workspaceBase);
        writer.Write(disks);
        writer.Write(MemoryMarshal.AsBytes(Framebuffer.AsSpan()));
        var payload = presentation.ToArray();
        CopperScreenAtomicFile.WriteSnapshot(path, stream =>
        {
            CopperScreenSlotPreview.Write(stream, _machine.CompletedFrames, Framebuffer, Width, Height);
            // The outer copy selects the bases before restoring hardware. The
            // copy inside the checksummed presentation verifies the choice.
            stream.Write(disks);
            _machine.SaveState(stream, payload, workspaceBase);
        }, beforePublish);
        _slotDirectory = directory;
    }

    private void PersistOutgoingMedia()
    {
        if (_privateState) return;
        if (IsCd32) SavePersistentStorage();
        _workspace?.CheckpointBeforeLoad(_machine);
    }

    internal void LoadSlot(string path, string recovery, bool interactive = false)
    {
        CopperScreenAtomicFile.ValidateDestination(path);
        LightweightA500Machine? candidate = null;
        try
        {
            var workspaceBase = _workspace?.SnapshotBase(create: false);
            var disks = new byte[_machine.FloppyDriveCount * DiskRecordSize];
            var paths = (string?[])_diskPaths.Clone();
            var mounts = (CopperScreenFloppyHistory.Mount?[])_adfMounts.Clone();
            var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
            byte[] presentation;
            using (var stream = File.OpenRead(path))
            {
                var preview = CopperScreenSlotPreview.Read(stream);
                stream.ReadExactly(disks);
                var originals = new LightweightA500Machine.StateDisk?[_machine.FloppyDriveCount];
                for (var drive = 0; drive < originals.Length; drive++)
                    originals[drive] = ResolveDisk(drive, disks.AsSpan(drive * DiskRecordSize, DiskRecordSize),
                        directory, workspaceBase, paths, mounts);
                candidate = _machine.CreateStateCandidate(stream, out presentation, workspaceBase, originals);
                if (candidate.CompletedFrames != preview.Field) throw new InvalidDataException("Slot preview mismatch.");
            }
            using var input = new MemoryStream(presentation, writable: false);
            using var reader = new BinaryReader(input);
            var version = reader.ReadInt32();
            if (version is not (1 or 2)) throw new InvalidDataException("Unsupported presentation state.");
            var width = reader.ReadInt32();
            var height = reader.ReadInt32();
            var buttons = reader.ReadByte();
            var joystick0 = reader.ReadByte();
            var joystick1 = reader.ReadByte();
            var fire = reader.ReadInt32();
            var haveFrame = reader.ReadBoolean();
            var interlace = reader.ReadBoolean();
            var field = reader.ReadInt32();
            if (width != candidate.FramebufferWidth || height != candidate.FramebufferHeight ||
                (uint)field > 1 || fire < 0)
                throw new InvalidDataException("Incompatible screen settings.");
            CopperScreenAdaptiveCpuClock.Checkpoint clock = default;
            if (_adaptiveCpuClock is not null)
                clock = CopperScreenAdaptiveCpuClock.Checkpoint.Read(reader, candidate.ActiveCpuClockMultiplier, version >= 2);
            else if (reader.ReadInt32() != 0 || candidate.ActiveCpuClockMultiplier != 1)
                throw new InvalidDataException("Incompatible CPU clock settings.");
            if (!disks.AsSpan().SequenceEqual(reader.ReadBytes(disks.Length)))
                throw new InvalidDataException("Mismatched floppy identities in save slot.");
            if (input.Length - input.Position != (long)width * height * 8)
                throw new InvalidDataException("Invalid interlace buffer.");
            var framebuffer = new int[checked(width * height * 2)];
            input.ReadExactly(MemoryMarshal.AsBytes(framebuffer.AsSpan()));

            if (interactive)
            {
                joystick0 = _joystick0;
                joystick1 = _joystick1;
                buttons = _mouseButtons;
                candidate.ResumeWithLiveControls(_machine, new(
                    (byte)(joystick0 | (_inputOptions.IsMousePort(0) ? 0 : 128)),
                    joystick1, (byte)(buttons | (fire > 0 ? 1 : 0)), 0, 0, 0));
            }

            // The input can be Previous itself. Stage the outgoing branch
            // first, but keep the old slot until its live saves have succeeded.
            WriteSlot(recovery, PersistOutgoingMedia);
            DetachDebugger();
            var old = _machine;
            _machine = candidate;
            candidate = null;
            paths.CopyTo(_diskPaths, 0);
            mounts.CopyTo(_adfMounts, 0);
            _mouseButtons = buttons;
            _joystick0 = joystick0;
            _joystick1 = joystick1;
            _fireFrames = fire;
            _nativeWidth = width;
            _nativeHeight = height;
            Framebuffer = framebuffer;
            _haveFrame = haveFrame;
            IsInterlaced = interlace;
            CompletedInterlaceField = field;
            _faulted = _audioAvailable = false;
            _privateState = true;
            _adaptiveCpuClock?.Restore(clock, _machine.JitStatistics.GetValueOrDefault());
            old.Dispose();
        }
        finally { candidate?.Dispose(); }
    }
}
