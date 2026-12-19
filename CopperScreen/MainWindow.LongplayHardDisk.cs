using Avalonia.Controls;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private async Task<CopperScreenGameLongplay?> CreateNewHardDiskLongplayAsync(Window owner, string source,
        string goal, LongplayLimits limits, GameLongplayCheckpoint? saved, string mediaFolder, CancellationToken token)
    {
        if (CopperScreenWhdLoadLaunch.IsGame(source))
        {
            var previous = _committedSettings.Clone();
            var remembered = CopperScreenWhdLoadSetup.Load(_recentSession.DataDirectory);
            var request = await PromptWhdLoadAsync(source, previous, remembered, owner);
            if (request == null) return null;
            token.ThrowIfCancellationRequested();
            using var launch = await Task.Run(() => CopperScreenWhdLoadLaunch.OpenAsync(request.Game, token), token);
            string? slave = launch.Slaves.Count == 1 ? launch.Slaves[0] :
                await ChooseWhdLoadSlaveAsync(launch.Slaves,
                    IsSameWhdLoadGame(remembered?.Game, request.Game) ? remembered?.Slave : null, token, owner);
            if (slave == null) return null;
            var staging = Directory.CreateTempSubdirectory("CopperScreen-Longplay-WHD-");
            try
            {
                return await Task.Run(async () =>
                {
                    // New longplays don't borrow any live save lease. Loader,
                    // Workbench and Kickstart are read using the normal launcher.
                    var draft = await launch.PrepareAsync(previous, request.Setup, slave, request.Data, staging.FullName, token);
                    return StartPrivate(draft);
                }, token);
            }
            finally
            {
                // Release the launcher's save lease before removing the isolated user-data tree.
                try { launch.Dispose(); }
                finally { staging.Delete(recursive: true); }
            }
        }

        // Do not open the original HDF as a guest-write target, even during cold
        // boot. A mounted image with a delta belongs in Continue current game.
        var hardfileDraft = _committedSettings.Clone();
        var temporary = Directory.CreateTempSubdirectory("CopperScreen-Longplay-HDF-");
        try
        {
            return await Task.Run(async () =>
            {
                string staged = Path.Combine(temporary.FullName, "source.hdf");
                await using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read,
                    1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
                {
                    if (File.Exists(source + ".copper-delta"))
                        throw new InvalidOperationException("This HDF has a saved delta. Open it normally, then continue from the current game.");
                    if (input.Length > 8L * 1024 * 1024 * 1024)
                        throw new NotSupportedException("A private longplay HDF is limited to 8 GiB per disk.");
                    await using var target = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                        1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    await input.CopyToAsync(target, 1024 * 1024, token);
                }
                hardfileDraft.HardDrives.Clear();
                hardfileDraft.HostDirectories.Clear();
                hardfileDraft.WhdLoadFull = false;
                Array.Clear(hardfileDraft.DriveDiskPaths);
                Array.Fill(hardfileDraft.DriveWriteProtected, true);
                hardfileDraft.HardDrives.Add(new(0, staged, false, 0,
                    hardfileDraft.KickstartSource == CopperScreenKickstartSource.CopperStart || hardfileDraft.ExternalFull
                        ? AmigaHardfileMountMode.RigidDiskBlock : AmigaHardfileMountMode.Auto));
                return StartPrivate(hardfileDraft);
            }, token);
        }
        finally { temporary.Delete(recursive: true); }

        CopperScreenGameLongplay StartPrivate(CopperScreenSettingsDraft draft)
        {
            token.ThrowIfCancellationRequested();
            using var session = new CopperScreenLightweightSession(draft.ToStartupOptions(AppContext.BaseDirectory));
            return session.CreateGameLongplay(goal, null, limits, saved, privateMedia: mediaFolder, token: token);
        }
    }
}
