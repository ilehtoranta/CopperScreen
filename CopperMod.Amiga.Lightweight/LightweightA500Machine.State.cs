// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using System.Security.Cryptography;
using Copper68k;

namespace CopperMod.Amiga.Lightweight;

public sealed partial class LightweightA500Machine
{
    /// <summary>Capture at a stopped instruction or field boundary on the execution owner.
    /// The caller retains the stream and may attach up to 16 MiB of presentation state.
    /// A host which automatically publishes DF0 writes can supply one immutable
    /// DD ADF base on both save and restore, after verifying the live image.</summary>
    public void SaveState(Stream destination, byte[]? presentation = null, ReadOnlyMemory<byte> managedDf0Base = default)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(destination);
        LightweightStatePort.Write(destination, port => TransferState(port, this, presentation ?? [], managedDf0Base));
    }

    // Longplay stores its own immutable bases, never creates a live delta journal.
    internal void SaveLongplayState(Stream destination)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(destination);
        LightweightStatePort.Write(destination, port => TransferState(port, this, [], default), commit: false);
    }

    /// <summary>Load against this stopped machine's configuration, ROMs and mounted media.
    /// The caller owns the returned machine. Dispose one machine before resuming the other.</summary>
    public LightweightA500Machine CreateStateCandidate(Stream source) => CreateStateCandidate(source, out _);

    public LightweightA500Machine CreateStateCandidate(Stream source, out byte[] presentation, ReadOnlyMemory<byte> managedDf0Base = default)
        => CreateStateCandidate(source, out presentation, managedDf0Base, null);

    // null entry keeps the current medium, a replacement with no image
    // restores an empty drive. The host resolves only user-approved media.
    internal readonly record struct StateDisk(LightweightFloppyImage? Image);

    internal LightweightA500Machine CreateStateCandidate(Stream source, out byte[] presentation,
        ReadOnlyMemory<byte> managedDf0Base, StateDisk?[]? originals, LightweightA500Configuration? isolated = null)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(source);
        LightweightA500Machine? candidate = null;
        byte[] extra = [];
        try
        {
            LightweightStatePort.Read(source, port =>
            {
                _hdf?.HostFs?.FlushPersistentStorage();
                // Mounts may have changed since power-on. Reuse only the
                // handles selected by the owner, never a path from the slot.
                if (isolated == null)
                {
                    var resume = _configuration;
                    if (_hdf?.CopperHdf is { IsPresent: true } drives)
                        resume = resume with { Hardfiles = drives.Hardfiles.Values.Select(d => d.ForResume()).ToArray() };
                    if (_a1200Io?.IdeMedia is { } ide)
                        resume = resume with { IdeMaster = resume.IdeMaster! with { Media = ide.ForResume() } };
                    candidate = CreateRestartCandidate(resume);
                }
                else candidate = new(isolated, _enableConservativeCpuLoopBatch, null, _rtc);
                extra = candidate.TransferState(port, this, [], managedDf0Base, originals);
            });
            presentation = extra;
            return candidate!;
        }
        catch
        {
            candidate?.Dispose();
            throw;
        }
    }

    // Interactive loads have a live keyboard and controllers. Exact replay
    // clients leave the restored controls untouched and submit their own input.
    internal void ResumeWithLiveControls(LightweightA500Machine live, LightweightInputState controls)
    {
        _keyboard.MatchKeys(in live._keyboard, Cycle);
        RefreshCiaInterruptCycle();
        if (_input.JoystickPort0 != controls.JoystickPort0 || _input.JoystickPort1 != controls.JoystickPort1 ||
            _input.MouseButtons != controls.MouseButtons)
            SubmitInput(controls);
        if (_cd32Pads == null) return;
        for (var port = 0; port < 2; port++)
        {
            var buttons = live._cd32Pads!.Buttons(port);
            // The serial word already being shifted belongs to the slot.
            if (_cd32Pads.Buttons(port) != buttons) SetCd32PadButtons(port, buttons);
        }
    }

    private byte[] TransferState(LightweightStatePort p, LightweightA500Machine source, byte[] presentation,
        ReadOnlyMemory<byte> managedDf0Base, StateDisk?[]? originals = null)
    {
        p.Match(CpuModel, "CPU");
        p.Match(_configuration.CpuExecutionMode, "CPU execution mode");
        p.Match(_configuration.CpuClockMultiplier);
        p.Match(_configuration.DisableM68060FpuOnReset);
        p.Match(_configuration.A600);
        p.Match(_configuration.ClearChipRamOnPowerUp);
        p.Match(_configuration.Cd32Region.HasValue);
        // Keep the existing region field and its encoding for older states.
        p.Match(_configuration.IsNtsc ? LightweightCd32Region.Ntsc : LightweightCd32Region.Pal);
        p.Match(_configuration.AgnusModel, "Agnus");
        p.Match(_configuration.DeniseModel, "Denise");
        p.Match(_configuration.RoboCop3DongleEnabled);
        p.Match(_configuration.FramebufferWidth);
        p.Match(_configuration.FramebufferHeight);
        p.Match(source._romLoaded, "Kickstart");
        p.Match(source._romImageOffset, "Kickstart offset");
        p.Match(source._romImageLength, "Kickstart size");
        p.Identity(SHA256.HashData(source._rom), "Kickstart");
        p.Match(source._extensionRomLoaded, "extension ROM");
        p.Match(source._extensionRomImageLength, "extension ROM size");
        p.Identity(SHA256.HashData(source._extensionRom), "extension ROM");
        if (p.Loading)
        {
            CopyFirmware(source);
            if (_akiko is not null) _akiko.Cd.Reopen(source._akiko!.Cd);
        }
        p.Match(_floppies.Length, "drive count");
        if (!managedDf0Base.IsEmpty)
            LightweightStatePort.Check(_floppies.Length > 0 && source._floppies[0].Mounted, "Managed DF0 is missing.");
        for (var i = 0; i < _floppies.Length; i++)
        {
            var drive = source._floppies[i];
            if (p.Loading && originals?[i] is { } original)
            {
                if (original.Image != null) MountDisk(i, original.Image);
                drive = _floppies[i];
            }
            _floppies[i].Transfer(p, drive, i == 0 ? managedDf0Base.Span : default);
        }
        p.Match(_fastRam is not null, "Fast RAM");
        if (_fastRam is not null)
        {
            _fastRam.TransferBoard(p);
            p.Block(_fastRam.Memory);
        }
        TransferHardware(p);
        TransferStorage(p);
        // Dispatch tables are reconstructed through side-effect-free bus reads, after
        // all mappings, RAM and device state have reached the checkpoint.
        var cpu = p.Buffer(p.Loading ? [] : M68kCheckpoint.Capture(_cpu), 4 * 1024 * 1024);
        if (p.Loading) M68kCheckpoint.Restore(_cpu, cpu);
        return p.Buffer(presentation, 16 * 1024 * 1024);
    }

    private void CopyFirmware(LightweightA500Machine source)
    {
        source._rom.CopyTo(_rom, 0);
        source._extensionRom.CopyTo(_extensionRom, 0);
        _romLoaded = source._romLoaded;
        _romImageOffset = source._romImageOffset;
        _romImageLength = source._romImageLength;
        _extensionRomLoaded = source._extensionRomLoaded;
        _extensionRomImageLength = source._extensionRomImageLength;
    }

    private void TransferStorage(LightweightStatePort p)
    {
        p.Match(_hdf is not null, "expansion devices");
        _hdf?.Transfer(p);
        if (_a1200Io?.IdeMedia is { } media) LightweightHdfBus.TransferDisk(p, media);
    }
}

internal sealed partial class LightweightRealTimeClock
{
    private void TransferCalendar(LightweightStatePort p)
    {
        var now = _nowProvider();
        var ticks = p.Value((now + _offset).Ticks);
        if (p.Loading) _offset = new DateTimeOffset(ticks, now.Offset) - now;
        if (p.Value(_heldTime.HasValue))
        {
            var held = _heldTime.GetValueOrDefault();
            _heldTime = new DateTimeOffset(p.Value(held.Ticks), TimeSpan.FromTicks(p.Value(held.Offset.Ticks)));
        }
        else _heldTime = null;
    }
}

internal sealed partial class LightweightStorageDrive
{
    private void TransferProfile(LightweightStatePort p)
    {
        p.Match(_profile.Version);
        p.Match(_profile.CommandMicroseconds);
        p.Match(_profile.Heads);
        p.Match(_profile.SectorsPerTrack);
        p.Match(_profile.RevolutionsPerMinute);
        p.Match(_profile.SeekBaseMicroseconds);
        p.Match(_profile.SeekPerCylinderMicroseconds);
        p.Match(_profile.HeadSwitchMicroseconds);
        p.Match(_profile.TrackSkewSectors);
        p.Match(_profile.ReadAheadBytes);
        p.Match(_profile.TransferBytesPerSecond);
    }
}
