using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal sealed partial class CopperScreenLightweightSession
{
    internal CopperScreenGameLongplay CreateGameLongplay(string goal, CopperScreenAdfImage? disk,
        LongplayLimits limits, GameLongplayCheckpoint? saved = null, string? cd = null)
    {
        if (_hasLongplayUnsafeStorage || _workspace != null || _adaptiveCpuClock != null)
            throw new NotSupportedException("Use a profile without mounted hard drives, host folders or adaptive CPU timing.");
        if (IsDiskSwapPending) throw new InvalidOperationException("Wait for the disk insertion to finish.");
        if (cd != null && !IsCd32 || disk != null && IsCd32)
            throw new NotSupportedException("Choose a floppy with an Amiga floppy profile, or an optical disc with a CD32 profile.");
        if (disk?.RequiresHighDensityDrive == true && (_driveTypes.Count == 0 || _driveTypes[0] != LightweightFloppyDriveType.HighDensity))
            throw new NotSupportedException("Choose a profile with a high-density drive for this disk.");
        if (disk != null && _machine.FloppyDriveCount == 0) throw new NotSupportedException("Use a profile with DF0.");
        using var source = new MemoryStream();
        _machine.SaveState(source);
        source.Position = 0;
        var machine = _machine.CreateStateCandidate(source);
        try
        {
            if (disk != null)
            {
                for (int i = 0; i < machine.FloppyDriveCount; i++) machine.EjectAdf(i);
                disk.Mount(machine, 0);
                machine.Reset();
            }
            if (cd != null)
            {
                machine.MountCd32Image(cd);
                machine.Reset();
            }
            for (int i = 0; i < machine.FloppyDriveCount; i++) machine.SetDriveWriteProtected(i, true);
            if (saved == null) return new(machine, goal, limits);
            using var origin = new MemoryStream(saved.Origin, writable: false);
            var original = machine.CreateStateCandidate(origin);
            machine.Dispose();
            machine = original;
            return CopperScreenGameLongplay.Resume(machine, saved);
        }
        catch { machine.Dispose(); throw; }
    }
}
