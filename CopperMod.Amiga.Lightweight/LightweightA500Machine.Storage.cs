using CopperDisk;

namespace CopperMod.Amiga.Lightweight;

public sealed partial class LightweightA500Machine
{
    private long _nextStorageCycle = long.MaxValue;
    private readonly bool _hasClockedStorage;
    internal bool HasClockedStorage => _hasClockedStorage;
    internal long NextStorageCycle => _nextStorageCycle;
    internal IReadOnlyDictionary<int, LightweightDriveTimingProfile> StorageTimings => _configuration.HardfileTimings;
    internal ILightweightStorageObserver? StorageObserver => _configuration.StorageObserver;
    private bool StorageInterruptAsserted =>
        _a1200Io?.InterruptAsserted == true || _hdf?.CopperHdf.TimedInterrupt == true || _akiko?.Cd.InterruptAsserted == true ||
        _fmv?.InterruptAsserted == true;
    internal void TickStorage(long cycle)
    {
        _akiko?.Step(cycle, this);
        _fmv?.Step(cycle);
        _a1200Io?.Step(cycle);
        _hdf?.CopperHdf.StepTimed(cycle);
        RefreshStorageSchedule(cycle);
    }
    internal void RefreshStorageSchedule(long cycle)
    {
        _nextStorageCycle = Math.Min(_a1200Io?.NextCycle ?? long.MaxValue, _hdf?.CopperHdf.NextTimedCycle ?? long.MaxValue);
        if (_akiko is not null) _nextStorageCycle = Math.Min(_nextStorageCycle, _akiko.NextCycle);
        if (_fmv is not null) _nextStorageCycle = Math.Min(_nextStorageCycle, _fmv.NextCycle);
        if (StorageInterruptAsserted)
            LatchHardwareInterrupt(0x0008, cycle, cpuVisibilityDelay: 0);
        RefreshNextDeviceCycle();
    }
    /// <summary>Flush host-backed storage on the machine owner without advancing guest time.</summary>
    public void FlushPersistentStorage()
    {
        _a1200Io?.Flush();
        if (_hdf == null) return;
        foreach (var disk in _hdf.CopperHdf.Hardfiles.Values)
            if (!disk.ReadOnly) disk.Flush();
        _hdf.HostFs?.FlushPersistentStorage();
    }

    /// <summary>Remove the medium from a copperhdf.device unit, between frames on the
    /// machine owner. TD_CHANGENUM advances and TD_CHANGESTATE reports no disk;
    /// media I/O fails with TDERR_DiskChanged (29) until <see cref="InsertHardfileMedia"/>.
    /// TD_ADDCHANGEINT interrupts are not caused: handlers poll TD_CHANGENUM.</summary>
    public void EjectHardfileMedia(int unit) => RequireCopperHdf().EjectMedia(unit);

    /// <summary>Insert an image into an attached copperhdf.device unit (ejecting the
    /// current one first if needed). TD_CHANGENUM advances once per eject and insert.</summary>
    public void InsertHardfileMedia(AmigaHardfileConfiguration configuration) => RequireCopperHdf().InsertMedia(configuration);

    /// <summary>The unit's TD_CHANGENUM value.</summary>
    public uint HardfileChangeCount(int unit) => RequireCopperHdf().ChangeCount(unit);

    private CopperHdfController RequireCopperHdf() =>
        _hdf?.CopperHdf ?? throw new InvalidOperationException("No copperhdf.device units are attached.");
}
