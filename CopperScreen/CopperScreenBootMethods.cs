namespace CopperScreen;

// Product choices are independent of the native Kickstart version in a profile.
internal enum CopperScreenBootMethod { MinimalDiskBoot, KickstartRom, CopperStart }

internal static class CopperScreenBootMethods
{
    public static bool CopperStartEnabled =>
#if COPPERSCREEN_ENABLE_COPPERSTART
        true;
#else
        false;
#endif

    public static CopperScreenBootMethod Method(CopperScreenSettingsDraft draft) => draft.KickstartSource switch
    {
        CopperScreenKickstartSource.MinimalDiskBoot => CopperScreenBootMethod.MinimalDiskBoot,
        CopperScreenKickstartSource.CopperStart => CopperScreenBootMethod.CopperStart,
        _ => CopperScreenBootMethod.KickstartRom
    };

    // Keep saved configuration slots 0–9 stable. A600 Mini has its own slot.
    public static int Choice(CopperScreenMachineModel model, CopperScreenBootMethod method) => method switch
    {
        CopperScreenBootMethod.MinimalDiskBoot => model == CopperScreenMachineModel.Amiga600 ? 10 : 6 + (int)model,
        _ when model == CopperScreenMachineModel.Amiga600 => 9,
        CopperScreenBootMethod.CopperStart => model == CopperScreenMachineModel.Amiga1200 ? 3 : 4 + (int)model,
        _ => (int)model
    };
}
