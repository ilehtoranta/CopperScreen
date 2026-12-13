namespace CopperScreen;

internal static class CopperScreenCopperzoidEditions
{
    internal const string ProfilePrefix = "bundled-copperzoid-";

    internal static bool IsEditionProfile(CopperScreenSettingsDraft draft) =>
        draft.Id.StartsWith(ProfilePrefix, StringComparison.Ordinal);

    internal static bool Available => CopperScreenBundledCopperOs.HasIgnitionSeed &&
        CopperScreenBundledCopperzoid.Floppy != null;

    internal static bool HasPreviousDisk(CopperScreenMachineModel model, string userData) =>
        model == CopperScreenMachineModel.Amiga1200
            ? CopperScreenBundledCopperOs.PreviousIgnitionDesktopPath(userData) != null
            : File.Exists(CopperScreenBundledCopperzoid.PersonalFloppyPath(userData));

    internal static CopperScreenSettingsDraft Prepare(CopperScreenSettingsDraft current,
        CopperScreenMachineModel model, bool ignition, string userData)
    {
        if (!Available) throw new InvalidOperationException("Copperzoid Ignition is not included in this build.");
        if (model is not (CopperScreenMachineModel.Amiga500 or CopperScreenMachineModel.Amiga500Ecs or CopperScreenMachineModel.Amiga1200))
            throw new ArgumentOutOfRangeException(nameof(model));

        var draft = CopperScreenLaunchWorkflow.SelectStartChoice(current,
            CopperScreenBootMethods.Choice(model, CopperScreenBootMethod.CopperStart));
        draft.Id = ProfilePrefix + (ignition ? "ignition-" : "previous-") + model.ToString().ToLowerInvariant();
        draft.DisplayName = ignition ? "Copperzoid Ignition" : "Copperzoid (existing disk)";
        draft.KickstartRomPath = CopperScreenBundledCopperOs.PrepareRom(userData);
        if (model == CopperScreenMachineModel.Amiga1200)
        {
            if (ignition) return CopperScreenBundledCopperOs.PrepareIgnitionDesktop(draft, userData);
            var path = CopperScreenBundledCopperOs.PreviousIgnitionDesktopPath(userData)
                ?? throw new FileNotFoundException("The existing Copperzoid hard disk is not available.");
            draft = CopperScreenLaunchWorkflow.SelectCopperOsHdf(draft, path);
            var previous = current.HardDrives.FirstOrDefault(d =>
                CopperScreenGameLibrary.SamePath(d.Path, path));
            draft.HardDrives[0] = previous ?? (draft.HardDrives[0] with { ReadOnly = false });
            return draft;
        }

        var personal = ignition
            ? CopperScreenBundledCopperzoid.PrepareIgnitionFloppy(CopperScreenBundledCopperzoid.Floppy!, userData)
            : CopperScreenBundledCopperzoid.PersonalFloppyPath(userData);
        if (!File.Exists(personal)) throw new FileNotFoundException("The existing Copperzoid floppy is not available.");
        draft.DriveDiskPaths[0] = personal;
        draft.DriveWriteProtected[0] = current.DriveDiskPaths[0] is { } currentDisk &&
            CopperScreenGameLibrary.SamePath(currentDisk, personal) && current.DriveWriteProtected[0] == true;
        draft.Input = draft.Input.WithPortAssignment(2, CopperScreenControllerProfile.NumpadJoystick.Id);
        return draft;
    }
}
