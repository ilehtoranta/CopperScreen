namespace CopperScreen;

internal sealed partial class CopperScreenRuntime
{
    private CopperScreenRecording? _recording;
    private Task<int>? _closingRecording;
    private string? _lastRecordingFailure;
    internal event Action<CopperScreenRuntime, string>? RecordingFailed;
    internal bool Recording => Volatile.Read(ref _recording) != null;

    internal async Task<CopperScreenCommandResult> SaveScreenshotAsync(string path, bool replace = false)
    {
        if (!Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase))
            return new(false, "Choose a .png file for the screenshot.", CurrentState);
        int[]? picture = null;
        int width = 0, height = 0;
        var result = await EnqueueAsync(session =>
        {
            picture = session.Framebuffer.ToArray();
            width = session.Width;
            height = session.Height;
            return new(true, "Screenshot", CurrentState);
        }).ConfigureAwait(false);
        if (!result.Success || picture == null) return result;
        try
        {
            await Task.Run(() =>
            {
                using var buffer = new MemoryStream();
                CopperScreenPng.Encode(buffer, picture, width, height);
                CopperScreenAtomicFile.Write(path, buffer.GetBuffer().AsSpan(0, (int)buffer.Length), replace);
            }).ConfigureAwait(false);
            return new(true, "Saved " + Path.GetFileName(path), CurrentState);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
            InvalidOperationException or NotSupportedException or ArgumentException)
        { return new(false, ex.Message, CurrentState); }
    }

    internal async Task<(byte[] State, byte[] Preview)> CaptureLongplayOriginAsync()
    {
        (byte[] State, byte[] Preview)? copy = null;
        var result = await EnqueueAsync(session =>
        {
            if (session is not CopperScreenLightweightSession { IsCd32: false } amiga || amiga.IsDiskSwapPending)
                return new(false, "Start a supported PAL A500 Lemmings game and wait for disk insertion first.", CurrentState);
            copy = CopperScreenLemmingsLongplay.CaptureOrigin(amiga.Machine);
            return new(true, "", CurrentState);
        }).ConfigureAwait(false);
        if (!result.Success || copy == null) throw new InvalidDataException(result.Message);
        return copy.Value;
    }

    internal async Task<CopperScreenGameLongplay> StartGameLongplayAsync(string goal, CopperScreenAdfImage? disk,
        LongplayLimits limits, CancellationToken token, GameLongplayCheckpoint? saved = null, string? cd = null, string? privateMedia = null)
    {
        CopperScreenGameLongplay? game = null;
        var result = await EnqueueAsync(session =>
        {
            token.ThrowIfCancellationRequested();
            if (session is not CopperScreenLightweightSession amiga)
                return new(false, "Start an Amiga session first.", CurrentState);
            game = amiga.CreateGameLongplay(goal, disk, limits, saved, cd, privateMedia, token);
            return new(true, "", CurrentState);
        }).ConfigureAwait(false);
        if (!result.Success || game == null) throw new InvalidDataException(result.Message);
        return game;
    }

    internal async Task<CopperScreenAiGameHint?> CaptureGameHintAsync(string question)
    {
        if (CopperScreenAiGameHint.ValidateQuestion(question) is not { } valid) return null;
        (int[] Pixels, int Width, int Height)? frame = null;
        var result = await EnqueueAsync(session =>
        {
            var width = session.Width;
            var height = session.Height;
            var pixels = session.Framebuffer;
            if (width is < 1 or > CopperScreenAiGameHint.MaxDimension ||
                height is < 1 or > CopperScreenAiGameHint.MaxDimension || pixels.Length != width * height)
                return new(false, "No game picture available.", CurrentState);

            frame = (pixels.ToArray(), width, height);
            return new(true, "", CurrentState);
        }).ConfigureAwait(false);
        if (!result.Success || frame is not { } captured) return null;
        return await Task.Run(() => CopperScreenAiGameHint.Create(
            captured.Pixels, captured.Width, captured.Height, valid)).ConfigureAwait(false);
    }

    internal Task<CopperScreenCommandResult> StartRecordingAsync(string path, bool replace = false)
        => EnqueueAsync(session =>
        {
            if (_recording != null) return new(false, "A recording is already in progress.", CurrentState);
            if (_closingRecording is { IsCompleted: false })
                return new(false, "Still closing the previous recording. Try again shortly.", CurrentState);
            _recording = new(path, _audioSampleRate, session.VideoVBlankHz, replace, OnRecordingFailure);
            _lastRecordingFailure = null;
            return new(true, "Recording " + _recording.Name, CurrentState);
        });

    private void RecordDebuggerField(CopperScreenLightweightSession session)
    {
        var pairs = session.TakeCompletedAudio(_audioBuffer);
        if (pairs > 0)
            _recording?.Submit(session.Framebuffer, session.Width, session.Height, _audioBuffer.AsSpan(0, pairs * AudioChannels));
    }

    internal async Task<CopperScreenCommandResult> StopRecordingAsync()
    {
        CopperScreenRecording? recording = null;
        Task<int>? closing = null;
        var result = await EnqueueAsync(_ =>
        {
            recording = _recording;
            if (recording == null)
            {
                // A user can press Stop just as the encoder reports an error.
                var reason = _lastRecordingFailure ?? "No recording is active.";
                _lastRecordingFailure = null;
                return new(false, reason, CurrentState);
            }
            closing = _closingRecording = recording.FinishAsync();
            _recording = null;
            return new(true, "", CurrentState);
        }).ConfigureAwait(false);
        if (!result.Success || recording == null || closing == null) return result;
        var count = await closing.ConfigureAwait(false);
        return new(count > 0, recording.Error ?? $"Saved {count} fields to {recording.Name}.", CurrentState);
    }

    // A write can fail after the guest pauses. Wake the owner even when
    // there is no next field, and never close a newer capture on its behalf.
    private void OnRecordingFailure(CopperScreenRecording source, string error)
        => Post(session =>
        {
            if (_recording != source) return;
            _recording = null;
            _closingRecording = source.FinishAsync();
            _lastRecordingFailure = error;
            session.SetStatusText(error);
            RecordingFailed?.Invoke(this, error);
        }, publishAfterExecute: true);
}
