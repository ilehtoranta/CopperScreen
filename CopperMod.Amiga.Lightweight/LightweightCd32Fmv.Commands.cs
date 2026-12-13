namespace CopperMod.Amiga.Lightweight;

internal sealed partial class LightweightCd32Fmv
{
    // CL450 manual §§11.3–4, 11.6. A single circular buffer has two
    // consumers. Decoder packet lookups and ordinary command execution
    // can overtake one another. Only their common prefix is free.
    private const int CommandCapacity = 126, CommandWords = 5;
    private const ushort NewPacket = 0x0408;
    private readonly ushort[] _commands = new ushort[CommandCapacity * CommandWords];
    private long _commandRead, _packetRead, _commandWrite, _packetStart;
    private bool _waitingForPicture;
    private Playback _playSetup;

    private Span<ushort> Entry(long index)
        => _commands.AsSpan((int)(index % CommandCapacity) * CommandWords, CommandWords);

    private void Command(long cycle)
    {
        var a = _hmem.AsSpan(0, CommandWords);
        Observe(cycle, "CMD", a[0], a[1], ((long)a[2] << 32) | ((long)a[3] << 16) | a[4]);
        if ((a[0] & 0x8000) != 0)
        {
            // Control commands run in the microapplication's interrupt
            // handler even if the decoder has stopped for more input.
            ExecuteCommand(a, cycle);
            return;
        }

        bool packet = a[0] == NewPacket;
        if (packet && _drained) FlushVideo();
        if (_commandWrite - Math.Min(_commandRead, _packetRead) == CommandCapacity ||
            (packet && (a[1] & 1) != 0))
        {
            // Both are host protocol violations. Report an error and keep
            // valid entries intact rather than overwriting unread PTS data.
            Post(Error, cycle);
            return;
        }
        if (packet) _packetOffset += a[1];
        else if (_packetRead == _commandWrite) _packetRead++;
        a.CopyTo(Entry(_commandWrite++));
        RunCommands(cycle);
    }

    private void RunCommands(long cycle)
    {
        while (_commandRead < _commandWrite)
        {
            var a = Entry(_commandRead);
            if (a[0] == NewPacket) { _commandRead++; continue; }
            if (_waitingForPicture) break;
            _commandRead++;
            ExecuteCommand(a, cycle);
        }
    }

    private long TakeTimestamp(long offset)
    {
        // Decode order, before a B-picture can overtake its reference.
        // Consume a packet at most once, even if several pictures start
        // inside it. A packet without a picture cannot lend its PTS forward.
        while (_packetRead < _commandWrite && _packetStart <= offset)
        {
            var a = Entry(_packetRead++);
            _packetStart += a[1];
            while (_packetRead < _commandWrite && Entry(_packetRead)[0] != NewPacket) _packetRead++;
            if (offset < _packetStart && (a[2] & 0x8000) != 0) return Timestamp(a[2], a[3], a[4]);
        }
        return -1;
    }

    private void TransferCommands(LightweightStatePort p)
    {
        // Serialize only occupied entries, in logical order. Rebase both
        // read pointers together so the FIFO need not retain its wrap phase.
        long first = Math.Min(_commandRead, _packetRead);
        int n = p.Count((int)(_commandWrite - first), CommandCapacity);
        int cmd = p.Count((int)(_commandRead - first), n);
        int pkt = p.Count((int)(_packetRead - first), n);
        _packetStart = p.Value(_packetStart);
        _waitingForPicture = p.Value(_waitingForPicture);
        _playSetup = p.Value(_playSetup);
        LightweightStatePort.Check(Math.Min(cmd, pkt) == 0 && _packetStart >= 0 &&
            _packetStart <= long.MaxValue - (long)n * ushort.MaxValue && Enum.IsDefined(_playSetup) &&
            (!_waitingForPicture || _play is not (Playback.Stopped or Playback.Paused)) &&
            (_playSetup == Playback.Stopped || _play == Playback.Playing));
        if (p.Loading)
        {
            first = 0;
            _commandWrite = n;
            _commandRead = cmd;
            _packetRead = pkt;
        }
        long end = _packetStart;
        for (int i = 0; i < n; i++)
        {
            var a = Entry(first + i);
            for (int j = 0; j < CommandWords; j++) a[j] = p.Value(a[j]);
            LightweightStatePort.Check((a[0] & 0x8000) == 0 && (i != pkt || a[0] == NewPacket));
            if (a[0] != NewPacket || i < pkt) continue;
            LightweightStatePort.Check((a[1] & 1) == 0);
            end += a[1];
        }
        LightweightStatePort.Check(end == _packetOffset);
    }
}
