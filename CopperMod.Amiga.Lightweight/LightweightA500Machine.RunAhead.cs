// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using Copper68k;

namespace CopperMod.Amiga.Lightweight;

public sealed partial class LightweightA500Machine
{
    internal bool HasRunAheadStorageConflict => _hdf != null || _a1200Io != null || _akiko != null;

    // Owner-thread only. Scratch produces pixels and never feeds state back
    // to the live machine. Only the owner can confirm uninterrupted execution.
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

        // The prior preview already includes the first (fields - 1) future
        // fields after one uninterrupted live step. A gap requires a fresh copy.
        internal ReadOnlySpan<int> Render(int fields, bool uninterrupted = false)
        {
            Source.ThrowIfDisposed();
            if (fields is not (1 or 2)) throw new ArgumentOutOfRangeException(nameof(fields));
            if (Source.InterlaceEnabled || Source.ProgrammableBeamEnabled) return [];
            if (uninterrupted && _scratch.CompletedFrames == Source.CompletedFrames + fields - 1)
                fields = 1;
            else
            {
                for (int i = 0; i < Source._floppies.Length; i++)
                    if (!_scratch._floppies[i].BindReadOnlyTracks(Source._floppies[i])) return [];

                // Both machines have identical fixed OCS geometry. Copy large
                // buffers once, retaining even partial lines and inactive pixels.
                Source._chipRam.CopyTo(_scratch._chipRam, 0);
                Source._slowRam.CopyTo(_scratch._slowRam, 0);
                if (Source._fastRam is { } fast) fast.Memory.CopyTo(_scratch._fastRam!.Memory, 0);
                _scratch._video.CopyPreviewBuffers(Source._video);
                _state.SetLength(0);
                Transfer(Source, new(_state, false));
                _state.Position = 0;
                Transfer(_scratch, new(_state, true));
                M68kCheckpoint.Restore(_scratch._cpu, M68kCheckpoint.Capture(Source._cpu));
            }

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
            machine._fastRam?.TransferBoard(port);
            machine.TransferHardware(port, preview: true);
        }

        public void Dispose()
        {
            _scratch.Dispose();
            _state.Dispose();
        }
    }
}

internal sealed partial class LightweightVideo
{
    internal void CopyPreviewBuffers(LightweightVideo source)
    {
        source._completed.CopyTo(_completed, 0);
        source._rendering.CopyTo(_rendering, 0);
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
