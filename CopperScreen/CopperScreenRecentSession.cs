using System.Diagnostics;
using System.Text.Json;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

// User-local launch preferences, separate from shipped and user-saved profiles.
internal sealed class CopperScreenRecentSession
{
    private const int MaximumRecentDisks = 8;
    private readonly string _directory;
    private readonly List<string> _recentDisks = [];
    private PlaythroughMedia[] _playthroughMedia = [];

    internal string?[] PlaythroughRoms() => _playthroughMedia.Select(m => m.Rom)
        .Concat(_kickstartRoms.Values.Select(rom => rom.Path)).ToArray();

    internal string?[] PlaythroughDisks() => _playthroughMedia.Select(m => m.Disk)
        .Concat(_recentDisks).Concat(_modelDisks.Values.SelectMany(d => d.Paths)).ToArray();

    internal void RememberPlaythrough(PlaythroughMedia match)
    {
        if (match == _playthroughMedia.FirstOrDefault()) return;
        _playthroughMedia = _playthroughMedia.Prepend(match).Distinct().Take(8).ToArray();
        Save(null, Volume, Muted);
    }
    private readonly Dictionary<string, NativeRom> _kickstartRoms = [];
    private readonly Dictionary<string, ModelDisks> _modelDisks = [];
    private readonly Dictionary<string, bool> _modelUsesMini = [];

    public CopperScreenRecentSession(string directory)
    {
        _directory = CopperScreenUserData.GetDirectory(directory);
        try
        {
            if (!File.Exists(HistoryPath)) return;
            var history = JsonSerializer.Deserialize<History>(File.ReadAllText(HistoryPath));
            if (history?.Version != 1) return;
            _playthroughMedia = (history.PlaythroughMedia ?? []).Where(m => m != null).Take(8).ToArray();
            Volume = double.IsFinite(history.Volume) ? Math.Clamp(history.Volume, 0, 100) : 100;
            Muted = history.Muted;
            var models = new CopperScreenAiModels(history.AiGameHintModel, history.AiDebuggerModel);
            AiModels = new(models.GameHint.Id, models.Debugger.Id);
            AiLongplayLimits = LongplayLimits.Normalize(history.AiLongplayMaxRequests, history.AiLongplayBudgetUsd);
            VideoOptions = history.VideoOptions?.Normalize() ?? new();
            LowLatency = history.LowLatency;
            RunAheadFields = history.RunAheadFields is 1 or 2 ? history.RunAheadFields : 0;
            Streaming = history.Streaming.Normalize(CopperScreenStreaming.Host);
            foreach (var path in (history.RecentDisks ?? []).Reverse()) RememberDisk(path);
            foreach (var entry in history.KickstartRoms ?? [])
                if (Enum.TryParse<CopperScreenMachineModel>(entry.Key, out var model) && Enum.IsDefined(model) &&
                    entry.Value is { } rom && IsNative(rom.Source) && Enum.IsDefined(rom.Version) && !string.IsNullOrWhiteSpace(rom.Path))
                    _kickstartRoms[model.ToString()] = rom;
            foreach (var entry in history.ModelUsesMini ?? [])
                if (Enum.TryParse<CopperScreenMachineModel>(entry.Key, out var model) && Enum.IsDefined(model))
                    _modelUsesMini[model.ToString()] = entry.Value;
            foreach (var entry in history.ModelDisks ?? [])
                if (Enum.TryParse<CopperScreenMachineModel>(entry.Key, out var model) && Enum.IsDefined(model) &&
                    entry.Value is { Paths.Length: 4, WriteProtected.Length: 4, Types.Length: 4, DriveCount: >= 1 and <= 4 } disks)
                    _modelDisks[model.ToString()] = disks;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        { LastError = $"Could not read saved preferences: {ex.Message}"; Debug.WriteLine(LastError); }
    }

    public static string DefaultDirectory => CopperScreenUserData.DefaultDirectory;
    public string DataDirectory => _directory;
    public string? LastError { get; private set; }
    private string MachinePath => Path.Combine(_directory, "last-machine.json");
    private string HistoryPath => Path.Combine(_directory, "recent-session.json");
    public double Volume { get; private set; } = 100;
    public bool Muted { get; private set; }
    internal CopperScreenAiModels AiModels { get; private set; } = new();

    internal bool RememberAiModels(CopperScreenAiModels selection)
    {
        var previous = AiModels;
        AiModels = new(selection.GameHint.Id, selection.Debugger.Id);
        Save(null, Volume, Muted);
        if (LastError == null) return true;
        AiModels = previous;
        return false;
    }
    internal LongplayLimits AiLongplayLimits { get; private set; } = LongplayLimits.Default;

    internal bool RememberAiLongplayLimits(LongplayLimits limits)
    {
        var previous = AiLongplayLimits;
        AiLongplayLimits = LongplayLimits.Normalize(limits.MaxRequests, limits.BudgetUsd);
        Save(null, Volume, Muted);
        if (LastError == null) return true;
        AiLongplayLimits = previous;
        return false;
    }

    internal LongplayVideoOptions VideoOptions { get; private set; } = new();

    internal bool RememberLongplayVideo(LongplayVideoOptions options)
    {
        var previous = VideoOptions;
        VideoOptions = options.Normalize();
        if (previous == VideoOptions) return true;
        Save(null, Volume, Muted);
        if (LastError == null) return true;
        VideoOptions = previous;
        return false;
    }

    internal bool LowLatency { get; set; }
    internal int RunAheadFields { get; set; }
    internal CopperScreenStreaming Streaming { get; set; } = default(CopperScreenStreaming).Normalize(CopperScreenStreaming.Host);
    public IReadOnlyList<string> RecentDisks => _recentDisks;

    public CopperScreenSettingsDraft? LoadMachine(string baseDirectory)
    {
        if (!File.Exists(MachinePath)) return null;
        if (!CopperScreenProfile.TryLoad(MachinePath, baseDirectory, out var profile, out var error, _directory))
        { LastError = error; return null; }
        var draft = CopperScreenSettingsDraft.FromProfile(profile);
        // Older preferences only remembered the last machine. Seed a missing
        // per-model default without overwriting a newer explicit ROM choice.
        if (!_kickstartRoms.ContainsKey(CopperScreenMachinePresets.Identify(draft).ToString()))
            RememberKickstart(draft, baseDirectory);
        if (!_modelDisks.ContainsKey(CopperScreenMachinePresets.Identify(draft).ToString()))
            RememberDisks(draft, baseDirectory);
        // Retain broken paths so the launcher can explain and repair them. Clearing
        // a missing CopperOS disk would silently turn a saved workspace into ROM-only boot.
        return draft;
    }

    public void RememberDisk(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        _recentDisks.RemoveAll(existing => string.Equals(existing, path, StringComparison.OrdinalIgnoreCase));
        _recentDisks.Insert(0, path);
        if (_recentDisks.Count > MaximumRecentDisks) _recentDisks.RemoveRange(MaximumRecentDisks, _recentDisks.Count - MaximumRecentDisks);
    }

    public void Save(CopperScreenSettingsDraft? machine, double volume, bool muted, string? baseDirectory = null)
    {
        Volume = double.IsFinite(volume) ? Math.Clamp(volume, 0, 100) : 100;
        Muted = muted;
        try
        {
            Directory.CreateDirectory(_directory);
            if (machine != null) TryRememberKickstart(machine, baseDirectory ?? AppContext.BaseDirectory);
            if (machine != null && (machine.KickstartSource == CopperScreenKickstartSource.MinimalDiskBoot ||
                IsNative(machine.KickstartSource) && !string.IsNullOrWhiteSpace(machine.KickstartRomPath)))
                _modelUsesMini[CopperScreenMachinePresets.Identify(machine).ToString()] = machine.KickstartSource == CopperScreenKickstartSource.MinimalDiskBoot;
            if (machine != null) TryRememberDisks(machine, baseDirectory ?? AppContext.BaseDirectory);
            if (machine != null) RememberConfiguration(machine, baseDirectory ?? AppContext.BaseDirectory);
            if (machine != null) CopperScreenProfileStore.SaveToPath(machine, MachinePath, baseDirectory: baseDirectory);
            CopperScreenUserData.WriteAtomically(HistoryPath, JsonSerializer.Serialize(new History { LowLatency = LowLatency, Streaming = Streaming,
                RunAheadFields = RunAheadFields, VideoOptions = VideoOptions, PlaythroughMedia = _playthroughMedia,
                Volume = Volume, Muted = Muted, RecentDisks = _recentDisks.ToArray(), KickstartRoms = _kickstartRoms, ModelDisks = _modelDisks, ModelUsesMini = _modelUsesMini,
                AiGameHintModel = AiModels.GameHint.Id, AiDebuggerModel = AiModels.Debugger.Id,
                AiLongplayMaxRequests = AiLongplayLimits.MaxRequests, AiLongplayBudgetUsd = AiLongplayLimits.BudgetUsd }));
            LastError = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { LastError = $"Could not save preferences: {ex.Message} Check your user-data folder permissions."; Debug.WriteLine(LastError); }
    }

    public void RememberKickstart(CopperScreenSettingsDraft draft, string baseDirectory)
    {
        if (TryRememberKickstart(draft, baseDirectory)) Save(null, Volume, Muted);
    }

    private string ConfigurationPath(int choice) => Path.Combine(_directory, "MachineDefaults", $"model-{choice}.json");

    public bool? ModelUsesMini(CopperScreenMachineModel model)
    {
        var key = model.ToString();
        if (_modelUsesMini.TryGetValue(key, out var usesMini)) return usesMini;
        return _kickstartRoms.ContainsKey(key) ? false : null;
    }

    public void RememberConfiguration(CopperScreenSettingsDraft draft, string baseDirectory)
    {
        var choice = CopperScreenLaunchWorkflow.StartChoice(draft);
        if (choice < 0) return;
        CopperScreenProfileStore.SaveToPath(draft, ConfigurationPath(choice), baseDirectory: baseDirectory);
    }

    public CopperScreenSettingsDraft RestoreConfiguration(CopperScreenSettingsDraft fallback, string baseDirectory)
    {
        var choice = CopperScreenLaunchWorkflow.StartChoice(fallback);
        if (choice < 0 || !File.Exists(ConfigurationPath(choice))) return fallback;
        if (!CopperScreenProfile.TryLoad(ConfigurationPath(choice), baseDirectory, out var profile, out var error, _directory))
            throw new InvalidDataException(error ?? "Could not restore the saved machine configuration.");
        var restored = CopperScreenSettingsDraft.FromProfile(profile);
        if (CopperScreenLaunchWorkflow.StartChoice(restored) != choice)
            throw new InvalidDataException("The saved machine configuration belongs to a different Amiga model.");
        return restored;
    }

    public void RememberDisks(CopperScreenSettingsDraft draft, string baseDirectory)
    {
        if (TryRememberDisks(draft, baseDirectory)) Save(null, Volume, Muted);
    }

    private bool TryRememberDisks(CopperScreenSettingsDraft draft, string baseDirectory)
    {
        if (!IsNative(draft.KickstartSource)) return false;
        try
        {
            var options = draft.ToStartupOptions(baseDirectory);
            _modelDisks[CopperScreenMachinePresets.Identify(draft).ToString()] = new(
                options.DriveDiskPaths.ToArray(), draft.DriveWriteProtected.ToArray(), draft.FloppyDriveTypes.ToArray(),
                draft.FloppyDriveCount, options.HardDrives.ToArray());
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException or FormatException or OverflowException)
        { return false; }
    }

    public CopperScreenSettingsDraft RestoreDisks(CopperScreenSettingsDraft draft, bool clearIfMissing = true)
    {
        if (!IsNative(draft.KickstartSource)) return draft;
        if (!clearIfMissing && !_modelDisks.ContainsKey(CopperScreenMachinePresets.Identify(draft).ToString())) return draft;
        Array.Clear(draft.DriveDiskPaths);
        Array.Fill(draft.DriveWriteProtected, true);
        Array.Clear(draft.FloppyDriveTypes);
        draft.FloppyDriveCount = 1;
        draft.HardDrives.Clear();
        if (_modelDisks.TryGetValue(CopperScreenMachinePresets.Identify(draft).ToString(), out var disks))
        {
            disks.Paths.CopyTo(draft.DriveDiskPaths, 0);
            disks.WriteProtected.CopyTo(draft.DriveWriteProtected, 0);
            disks.Types.CopyTo(draft.FloppyDriveTypes, 0);
            draft.FloppyDriveCount = disks.DriveCount;
            draft.HardDrives.AddRange(disks.HardDrives ?? []);
        }
        return draft;
    }

    private sealed record ModelDisks(string?[] Paths, bool?[] WriteProtected, LightweightFloppyDriveType[] Types,
        int DriveCount, CopperScreenHardfileSettings[] HardDrives);

    private bool TryRememberKickstart(CopperScreenSettingsDraft draft, string baseDirectory)
    {
        if (!IsNative(draft.KickstartSource) || string.IsNullOrWhiteSpace(draft.KickstartRomPath)) return false;
        try
        {
            var path = draft.ToStartupOptions(baseDirectory).KickstartRomPath;
            if (string.IsNullOrWhiteSpace(path)) return false;
            var model = CopperScreenMachinePresets.Identify(draft);
            var rom = new NativeRom(path, draft.KickstartSource, draft.RomVersion);
            if (_kickstartRoms.GetValueOrDefault(model.ToString()) == rom) return false;
            if (draft.ExternalFull || draft.ExternalMini)
                CopperScreenKickstartRomArchive.ReadSelectedCopperStart(path, rom.Version, out _);
            else
                _ = CopperScreenKickstartRomArchive.ReadNativeRom(path, rom.Version);
            _kickstartRoms[model.ToString()] = rom;
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException or FormatException or OverflowException)
        { return false; } // Invalid selections never replace a working default.
    }

    public CopperScreenSettingsDraft RestoreKickstart(CopperScreenSettingsDraft draft)
    {
        if (IsNative(draft.KickstartSource) && _kickstartRoms.TryGetValue(CopperScreenMachinePresets.Identify(draft).ToString(), out var rom))
        {
            draft.KickstartRomPath = rom.Path;
            draft.KickstartSource = rom.Source;
            draft.RomVersion = rom.Version;
        }
        return draft;
    }

    private static bool IsNative(CopperScreenKickstartSource source) => source is
        CopperScreenKickstartSource.Kickstart13Rom or CopperScreenKickstartSource.Kickstart31Rom or CopperScreenKickstartSource.KickstartRom;

    private sealed record NativeRom(string Path, CopperScreenKickstartSource Source, KickstartVersion Version);

    // Restore changes the selected machine, not volume/mute or recent floppy
    // history. Persist this single atomic record before committing the UI draft.
    // Let failure reach the restore transaction so it can discard its new copies.
    internal void RememberRestoredMachine(CopperScreenSettingsDraft machine, string baseDirectory)
    {
        CopperScreenProfileStore.SaveToPath(machine, MachinePath, baseDirectory: baseDirectory);
        LastError = null;
    }

    private sealed class History
    {
        public int Version { get; set; } = 1;
        public double Volume { get; set; } = 100;
        public bool Muted { get; set; }
        public bool LowLatency { get; set; }
        public int RunAheadFields { get; set; }
        public CopperScreenStreaming Streaming { get; set; }
        public PlaythroughMedia[]? PlaythroughMedia { get; set; }
        public string[]? RecentDisks { get; set; }
        public Dictionary<string, NativeRom>? KickstartRoms { get; set; }
        public Dictionary<string, ModelDisks>? ModelDisks { get; set; }
        public Dictionary<string, bool>? ModelUsesMini { get; set; }
        public string? AiGameHintModel { get; set; }
        public string? AiDebuggerModel { get; set; }
        public LongplayVideoOptions? VideoOptions { get; set; }
        public int? AiLongplayMaxRequests { get; set; }
        public decimal? AiLongplayBudgetUsd { get; set; }
    }
}
