using Copper68k;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal sealed partial class CopperScreenRuntime
{
    private int _runAheadFields;
    private bool _continueRunAhead;
    private bool _runAheadInput;
    private LightweightA500Machine.RunAheadPreview? _runAhead;
    private volatile string? _runAheadStatus;
    internal string? RunAheadStatus => _runAheadStatus;

    internal void SetRunAhead(int fields) => Post(_ => ConfigureRunAhead(fields));

    private void ConfigureRunAhead(int fields)
    {
        _runAhead?.Dispose();
        _runAhead = null;
        _continueRunAhead = false;
        _runAheadFields = 0;
        _runAheadStatus = null;
        if (fields is not (1 or 2)) return;
#if LOCAL_LATENCY || COPPERSCREEN_LIVE_PROBE
        _runAheadStatus = "Diagnostic build";
#else
        if (_emulator is not CopperScreenLightweightSession session || session.IsCd32)
        {
            _runAheadStatus = "Unavailable";
            return;
        }
        var machine = session.Machine;
        _runAheadStatus = machine.IsEcsDenise || machine.CpuModel != M68kCpuModel.M68000 ? "Requires OCS and 68000" :
            machine.RtcEnabled ? "RTC enabled" : machine.HasRunAheadStorageConflict ? "Floppy only" : null;
        if (_runAheadStatus == null) _runAheadFields = fields;
#endif
    }

    // A changed input needs a full two-field rebuild. Spend the idle part of
    // the current audio period on that work. Keep at most one completed field
    // on the owner and publish only when the sink accepts its ordinary refill.
    private bool CanPrepareRunAhead() =>
        _runAheadFields == 2 && _runAheadStatus == "Active" && _audioWaitHandles != null &&
        _audio is { IsClockRunning: true, NeedsPrefill: false, BufferCapacity: > CriticalQueuedAudioBuffers } &&
        _emulator is CopperScreenLightweightSession { RunAheadBlocker: null };

    private bool WaitForRunAheadAudioSlot()
    {
        while (_running && _audio!.QueuedBufferCount >= TargetBuffers)
        {
            if (!_audio.IsClockRunning) return false;
            WaitHandle.WaitAny(_audioWaitHandles!, 50);
        }
        return _running;
    }

    // Only the reserved display slot can receive speculative pixels. Recording,
    // audio, save slots and the session framebuffer always use the live field.
    private void RenderRunAhead(int[] destination)
    {
        var session = (CopperScreenLightweightSession)_emulator;
        try
        {
            if (_runAhead != null && _runAhead.Source != session.Machine)
            {
                _runAhead.Dispose();
                _runAhead = null;
                _continueRunAhead = false;
            }
            if (session.RunAheadBlocker is { } blocker)
                _runAheadStatus = blocker;
            else
            {
                _runAhead ??= new(session.Machine);
                var pixels = _runAhead.Render(_runAheadFields, _continueRunAhead);
                if (!pixels.IsEmpty)
                {
                    session.CopyPreview(pixels, destination);
                    _runAheadStatus = "Active";
                    _continueRunAhead = session.CanContinueRunAhead;
                    return;
                }
                _runAheadStatus = "Video mode unavailable";
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            ConfigureRunAhead(0);
            _runAheadStatus = "Preview failed";
        }
        _continueRunAhead = false;
        session.Framebuffer.CopyTo(destination, 0);
    }
}

internal sealed partial class CopperScreenLightweightSession
{
    // A timed fire release in CompleteField can change input without a command.
    internal bool CanContinueRunAhead => _fireFrames == 0 && !UsesAdaptiveCpuClock;

    internal string? RunAheadBlocker
    {
        get
        {
            if (_workspace != null) return "Floppy only";
            if (_debugger is { Recording: true } or { HasStops: true }) return "Debugger active";
            if (IsInterlaced || _machine.ProgrammableBeamEnabled) return "Requires progressive video";
            if (IsDiskSwapPending) return "Disk swap";
            for (int i = 0; i < _machine.FloppyDriveCount; i++)
                if (_machine.IsDriveMounted(i) && !_machine.IsDriveWriteProtected(i)) return "Writable floppy";
            return null;
        }
    }

    internal void CopyPreview(ReadOnlySpan<int> pixels, int[] destination) =>
        CopyField(pixels, destination, false, 0);
}
