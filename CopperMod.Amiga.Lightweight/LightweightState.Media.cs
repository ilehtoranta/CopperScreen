// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace CopperMod.Amiga.Lightweight;

internal sealed partial class LightweightFloppyDrive
{
    // Extended ADF writes modify the private MFM tracks. Retain the immutable
    // prepared image just as sector-backed media retain their original bytes.
    private LightweightIpfImage? _preservedBase;

    private void TransferDisk(LightweightStatePort p, LightweightFloppyDrive source, ReadOnlySpan<byte> managedBase)
    {
        LightweightStatePort.Check(p.Optional(_timing.Seed) == _timing.Seed &&
            p.Optional(_timing.SpindlePhaseCcks) == _timing.SpindlePhaseCcks &&
            p.Optional(_timing.MotorReadyDelayCycles) == _timing.MotorReadyDelayCycles,
            "Floppy timing mismatch.");
        p.Match(source.Mounted, "floppy");
        if (!source.Mounted) return;
        p.Match(source.Format, "floppy format");
        if (!managedBase.IsEmpty)
            LightweightStatePort.Check(managedBase.Length == StandardAdfBytes &&
                source._image?.Length == StandardAdfBytes && source.Format == LightweightFloppyFormat.Adf,
                "Managed DF0 requires a standard DD ADF.");
        p.Identity(managedBase.IsEmpty ? source.BaseDigest() : SHA256.HashData(managedBase), "floppy");
        if (p.Loading && !ReferenceEquals(this, source))
        {
            if (!managedBase.IsEmpty) MountReadOnly(managedBase, source.Format);
            else if (source._image is { } sectors) MountReadOnly(sectors, source.Format);
            else MountPreserved(source._preservedBase!, source.Format);
        }
        // Dirty here means changed since insertion, even after an explicit export.
        // Store exact track bits, including partially written and non-DOS sectors.
        for (var i = 0; i < _tracks!.Length; i++)
        {
            // Autosaved workspaces may already differ from the immutable
            // base when inserted. Preserve those tracks too. Capture must
            // leave the live drive's dirty flags and export behavior intact.
            const int trackBytes = 11 * 512;
            var changed = _dirtyTracks[i] || (!p.Loading && !managedBase.IsEmpty &&
                !managedBase.Slice(i * trackBytes, trackBytes).SequenceEqual(_image.AsSpan(i * trackBytes, trackBytes)));
            changed = p.Value(changed);
            if (p.Loading) _dirtyTracks[i] = changed;
            if (!changed) continue;
            LightweightStatePort.Check(CanWrite);
            p.Block(_tracks[i]);
        }
    }

    private byte[] BaseDigest()
    {
        if (_image is not null) return SHA256.HashData(_image);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var image = _preservedBase!;
        hash.AppendData(BitConverter.GetBytes(image.Seed));
        hash.AppendData(MemoryMarshal.AsBytes(image.Lengths.AsSpan()));
        for (var i = 0; i < image.Tracks.Length; i++)
        {
            hash.AppendData(image.Tracks[i]);
            if (image.WeakMasks[i] is { } weak) hash.AppendData(weak);
            if (image.CellDeadlines[i] is { } deadlines) hash.AppendData(MemoryMarshal.AsBytes(deadlines.AsSpan()));
        }
        return hash.GetHashAndReset();
    }

    private void BindRestoredTrack(LightweightStatePort p)
    {
        if (!p.Loading) return;
        LightweightStatePort.Check((uint)Cylinder <= LastMechanicalCylinder && _trackBits > 0 &&
            _bitRateDenominator > 0 && (uint)BitPosition < (uint)_trackBits);
        var track = Cylinder * 2 + Head;
        if (_tracks is null || track >= _tracks.Length) return;
        _currentTrack = _tracks[track];
        _currentUnstableMask = _unstableMasks?[track];
        _currentDeadlines = _cellDeadlines?[track];
        LightweightStatePort.Check(_trackBits == (_trackLengths?[track] ?? _currentTrack.Length * 8));
    }
}

internal sealed partial class LightweightAkikoCd
{
    internal void Reopen(LightweightAkikoCd source)
    {
        if (source._image is not null) _image = source._image.Reopen();
    }

    private void TransferDisc(LightweightStatePort p)
    {
        p.Match(_image is not null, "CD");
        _image?.Transfer(p);
    }
}

internal sealed partial class LightweightCd32DiscImage
{
    private string _sourcePath = string.Empty;
    internal LightweightCd32DiscImage Reopen() => Open(_sourcePath);

    internal void Transfer(LightweightStatePort p)
    {
        p.Match(SectorCount, "CD size");
        p.Match(_tracks.Length, "CD tracks");
        for (var i = 0; i < _tracks.Length; i++)
        {
            var track = _tracks[i];
            p.Match(track.Number);
            p.Match(track.StartLba);
            p.Match(track.IndexZeroLba);
            p.Match(track.Audio);
            p.Match(track.Mode2);
            p.Match(_sources[i].Offset);
            p.Match(_sources[i].FirstLba);
            p.Match(_sources[i].SectorBytes);
        }
        // Hash handles, including staged ZIP entries. RandomAccess leaves the
        // worker's decoder and stream position alone.
        _ready.Wait();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[128 * 1024];
        foreach (var file in _files.OfType<FileStream>())
        {
            var handle = file.SafeFileHandle;
            var size = RandomAccess.GetLength(handle);
            hash.AppendData(BitConverter.GetBytes(size));
            for (long offset = 0; offset < size;)
            {
                var count = RandomAccess.Read(handle, buffer.AsSpan(0, (int)Math.Min(buffer.Length, size - offset)), offset);
                if (count == 0) throw new EndOfStreamException("CD track changed while saving.");
                hash.AppendData(buffer.AsSpan(0, count));
                offset += count;
            }
        }
        p.Identity(hash.GetHashAndReset(), "CD contents");
        var requested = p.Value(_requestedLba);
        if (p.Loading && requested != -1) LightweightStatePort.Check(Request(requested));
    }
}
