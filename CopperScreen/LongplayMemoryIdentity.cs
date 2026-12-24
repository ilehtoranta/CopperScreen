#if COPPERPLAY_SCOPED_MEMORY
using System.Security.Cryptography;
using System.Text;
using CopperPlay;

namespace CopperScreen;

internal static class LongplayMemoryIdentity
{
    // A verified, explicitly selected floppy edition identifies a title across
    // configurations. A mechanical scope also includes the profile. Unknown
    // media/current-session origins use snapshot isolation instead.
    internal static (string SkillScope,string ProcedureScope) ForFloppy(string profile,ReadOnlySpan<byte> data)
    {
        string title=GameMemoryScope.Fingerprint("floppy-content-v1",data);
        string configuration=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(profile)));
        return (GameMemoryScope.Fingerprint("floppy-profile/"+configuration,Encoding.ASCII.GetBytes(title)),title);
    }
}
#endif
