using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal sealed partial class CopperScreenLightweightSession
{
    internal CopperScreenGameLongplay CreateGameLongplay(string goal, CopperScreenAdfImage? disk,
        LongplayLimits limits, GameLongplayCheckpoint? saved = null, string? cd = null, string? privateMedia = null, CancellationToken token = default)
    {
        if (_hasLongplayUnsafeStorage || _workspace != null || _adaptiveCpuClock != null)
            throw new NotSupportedException("Unmanaged host folders, CopperOS workspaces and adaptive CPU timing are not supported in longplay.");
        if (IsDiskSwapPending) throw new InvalidOperationException("Wait for the disk insertion to finish.");
        if (cd != null && !IsCd32 || disk != null && IsCd32)
            throw new NotSupportedException("Choose a floppy with an Amiga floppy profile, or an optical disc with a CD32 profile.");
        if (disk?.RequiresHighDensityDrive == true && (_driveTypes.Count == 0 || _driveTypes[0] != LightweightFloppyDriveType.HighDensity))
            throw new NotSupportedException("Choose a profile with a high-density drive for this disk.");
        if (disk != null && _machine.FloppyDriveCount == 0) throw new NotSupportedException("Use a profile with DF0.");
        if (_machine.LongplayHasPrivateMedia && privateMedia == null)
            throw new InvalidOperationException("Choose a local output folder for the private hardfile copies.");
        if (_machine.LongplayHasPrivateMedia && (disk != null || cd != null))
            throw new NotSupportedException("For a new floppy or optical run, use a profile without mounted hardfiles.");
        using var source = new MemoryStream();
        if (saved != null && _machine.LongplayHasPrivateMedia)
            source.Write(saved.Origin);
        else _machine.SaveLongplayState(source);
        source.Position = 0;
        var machine = _machine.LongplayHasPrivateMedia
            ? _machine.CreateLongplayStorageCandidate(source, privateMedia!, saved != null, token)
            : _machine.CreateStateCandidate(source);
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
#if COPPERPLAY_SCOPED_MEMORY
            if (saved == null)
            {
                // A new floppy selection identifies an exact edition, independent
                // of host path. CD/HDF/current-session starts can be multi-title
                // media; keep those conservatively separated by snapshot.
                if(disk==null) return new(machine,goal,limits);
                var scope=LongplayMemoryIdentity.ForFloppy(ProfileName,disk.Data);
                return new(machine,goal,limits,scope.SkillScope,scope.ProcedureScope);
            }
#else
            if (saved == null) return new(machine, goal, limits);
#endif
            if (_machine.LongplayHasPrivateMedia) return CopperScreenGameLongplay.Resume(machine, saved);
            using var origin = new MemoryStream(saved.Origin, writable: false);
            var original = machine.CreateStateCandidate(origin);
            machine.Dispose();
            machine = original;
            return CopperScreenGameLongplay.Resume(machine, saved);
        }
        catch { machine.Dispose(); throw; }
    }
}
