// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using Copper68k;

namespace CopperMod.Amiga.Lightweight;

public sealed partial class LightweightA500Machine
{
    internal bool HasRunAheadStorageConflict => _hdf != null || _a1200Io != null || _akiko != null;

    // Owner-thread only. The scratch machine never survives as an independent
    // timeline. Restore every field from the stopped owner, including live input.
    internal sealed class RunAheadPreview : IDisposable
    {
        internal LightweightA500Machine Source { get; }
        private readonly LightweightA500Machine _scratch;
        private readonly MemoryStream _state = new();

        internal RunAheadPreview(LightweightA500Machine source)
        {
            if (source.CpuModel != M68kCpuModel.M68000 || source.IsEcsDenise || source._rtc != null ||
                source.HasRunAheadStorageConflict)
                throw new NotSupportedException("Run-ahead requires a floppy-only OCS 68000 without RTC.");
            Source = source;
            _scratch = new(source._configuration, source._enableConservativeCpuLoopBatch);
            _scratch.CopyFirmware(source);
        }

        // Reuse the device checkpoint layout in memory. No file format, disk
        // conversion, storage commits, shared controllers or speculative I/O.
        internal ReadOnlySpan<int> Render(int fields)
        {
            Source.ThrowIfDisposed();
            if (fields is not (1 or 2)) throw new ArgumentOutOfRangeException(nameof(fields));
            if (Source.InterlaceEnabled || Source.ProgrammableBeamEnabled) return [];
            for (int i = 0; i < Source._floppies.Length; i++)
                if (!_scratch._floppies[i].BindReadOnlyTracks(Source._floppies[i])) return [];

            _state.SetLength(0);
            Transfer(Source, new(_state, false));
            _state.Position = 0;
            Transfer(_scratch, new(_state, true));
            M68kCheckpoint.Restore(_scratch._cpu, M68kCheckpoint.Capture(Source._cpu));
            for (int i = 0; i < fields; i++)
            {
                _scratch.ExecuteFrame();
                if (_scratch.UnsupportedActiveFeature != null || _scratch.InterlaceEnabled || _scratch.ProgrammableBeamEnabled ||
                    _scratch.FramebufferWidth != Source.FramebufferWidth || _scratch.FramebufferHeight != Source.FramebufferHeight ||
                    _scratch.FixedHorizontalBlank != Source.FixedHorizontalBlank) return [];
            }
            return _scratch.Framebuffer.Span;
        }

        private static void Transfer(LightweightA500Machine machine, LightweightStatePort port)
        {
            foreach (var drive in machine._floppies) drive.TransferMechanism(port);
            if (machine._fastRam is { } fast)
            {
                fast.TransferBoard(port);
                port.Block(fast.Memory);
            }
            machine.TransferHardware(port);
        }

        public void Dispose()
        {
            _scratch.Dispose();
            _state.Dispose();
        }
    }
}

internal sealed partial class LightweightFloppyDrive
{
    // Track data is immutable for the duration of a preview. The mechanism
    // (including protection and spindle phase) is restored separately.
    internal bool BindReadOnlyTracks(LightweightFloppyDrive source)
    {
        if (source.Mounted && !source.WriteProtected) return false;
        _tracks = source._tracks;
        _trackLengths = source._trackLengths;
        _unstableMasks = source._unstableMasks;
        _cellDeadlines = source._cellDeadlines;
        _currentTrack = source._currentTrack;
        _currentUnstableMask = source._currentUnstableMask;
        _currentDeadlines = source._currentDeadlines;
        return true;
    }
}
