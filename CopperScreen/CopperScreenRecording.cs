using System.Buffers;
using System.Buffers.Binary;

namespace CopperScreen;

internal sealed class CopperScreenRecording
{
    private sealed record Packet(int[] Picture, int Width, int Height, byte[] Audio, int AudioBytes)
    {
        internal void Release()
        {
            ArrayPool<int>.Shared.Return(Picture);
            ArrayPool<byte>.Shared.Return(Audio);
        }
    }

    // A resume can fill the entire audio reserve in one burst. Keep the
    // backlog bounded. Never hold this lock while compressing or writing.
    private const int Capacity = CopperScreenRuntime.AudioOutputBufferCount;
    private readonly Queue<Packet> _queue = new(Capacity);
    private bool _closed;
    private readonly string _destination;
    private readonly bool _replace;
    private readonly int _rate;
    private readonly double _hz;
    private readonly Task<int> _worker;
    private readonly Action<CopperScreenRecording, string>? _onFailure;
    private string? _error;
    internal string? Error => Volatile.Read(ref _error);
    internal string Name => Path.GetFileName(_destination);

    internal CopperScreenRecording(string path, int rate, double hz, bool replace = false,
        Action<CopperScreenRecording, string>? onFailure = null)
    {
        _destination = Path.GetFullPath(path);
        if (!Path.GetExtension(path).Equals(".mkv", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("Choose a .mkv file for lossless video and PCM sound.");
        CopperScreenAtomicFile.ValidateDestination(_destination);
        _replace = replace;
        if (!replace && File.Exists(_destination)) throw new IOException("Choose a new file name for the recording.");
        if (!Directory.Exists(Path.GetDirectoryName(_destination))) throw new DirectoryNotFoundException("Choose an existing folder for the recording.");
        _rate = rate;
        _hz = hz;
        _onFailure = onFailure;
        // The guest owner must not wait for a thread pool slot to become
        // available. Only an active recording owns this consumer thread.
        _worker = Task.Factory.StartNew(Encode, CancellationToken.None,
            TaskCreationOptions.LongRunning | TaskCreationOptions.DenyChildAttach, TaskScheduler.Default);
    }

    internal void Submit(int[] pixels, int width, int height, ReadOnlySpan<float> pcm)
    {
        if (Error != null) return;
        // Limit the worst-case queue even for programmable monitor modes.
        if (width <= 0 || height <= 0 || (long)width * height != pixels.Length ||
            pixels.Length > 2_097_152 || pcm.Length is 0 or > 8192 || (pcm.Length & 1) != 0)
        {
            Fail("Unsupported picture size or missing PCM audio.");
            return;
        }
        var copy = ArrayPool<int>.Shared.Rent(pixels.Length);
        var sound = ArrayPool<byte>.Shared.Rent(pcm.Length * 2);
        pixels.CopyTo(copy, 0);
        for (var i = 0; i < pcm.Length; i++)
        {
            var sample = (short)Math.Clamp(MathF.Round(pcm[i] * 32768f), short.MinValue, short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(sound.AsSpan(2 * i), sample);
        }
        var packet = new Packet(copy, width, height, sound, 2 * pcm.Length);
        lock (_queue)
        {
            if (!_closed && _queue.Count < Capacity)
            {
                _queue.Enqueue(packet);
                Monitor.Pulse(_queue);
                return;
            }
        }
        packet.Release();
        Fail("The encoder or destination could not keep up. Recording stopped before dropping a field.");
    }

    private Packet? Next()
    {
        lock (_queue)
        {
            while (!_closed && _queue.Count == 0) Monitor.Wait(_queue);
            return _queue.TryDequeue(out var packet) ? packet : null;
        }
    }

    private void CloseInput()
    {
        lock (_queue)
        {
            _closed = true;
            Monitor.Pulse(_queue);
        }
    }

    private void Fail(string message)
    {
        if (Interlocked.CompareExchange(ref _error, message, null) != null) return;
        CloseInput();
        _onFailure?.Invoke(this, message);
    }

    private int Encode()
    {
        var path = Path.Combine(Path.GetDirectoryName(_destination)!, $".capture-{Guid.NewGuid():N}.partial");
        try
        {
            int count;
            using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 131072))
            {
                CopperScreenMatroska? movie = null;
                try
                {
                    while (Next() is { } packet)
                    {
                        try
                        {
                            if (Error != null) break;
                            movie ??= new(output, packet.Width, packet.Height, _rate, _hz);
                            movie.Write(packet.Picture.AsSpan(0, packet.Width * packet.Height), packet.Width, packet.Height,
                                packet.Audio.AsSpan(0, packet.AudioBytes));
                        }
                        finally { packet.Release(); }
                    }
                    count = movie?.Count ?? 0;
                }
                finally { movie?.Dispose(); }
                output.Flush(flushToDisk: true);
            }
            if (count == 0) { Fail("No fields recorded. Resume the session before stopping."); return 0; }
            if (Error != null) return 0;
            CopperScreenAtomicFile.ValidateDestination(_destination);
            File.Move(path, _destination, _replace);
            return count;
        }
        catch (Exception ex) { Fail("Video capture failed. " + ex.Message); return 0; }
        finally
        {
            CloseInput();
            while (Next() is { } pending) pending.Release();
            try { File.Delete(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { Fail("Could not remove the incomplete recording. " + path); }
        }
    }

    internal async Task<int> FinishAsync()
    {
        CloseInput();
        try { return await _worker.WaitAsync(TimeSpan.FromSeconds(15)).ConfigureAwait(false); }
        catch (TimeoutException) { Fail("Timed out while closing the recording. Check the destination."); return 0; }
    }
}
