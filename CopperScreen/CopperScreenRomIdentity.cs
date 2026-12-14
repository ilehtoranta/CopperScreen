using System.Buffers.Binary;
using System.Security.Cryptography;

namespace CopperScreen;

// Identification runs on decoded bytes. Release qualification is a separate decision.
internal static class CopperScreenRomIdentity
{
    internal static CopperScreenRomEntry? IdentifyFirmware(string path, ReadOnlySpan<byte> rom)
    {
        if (rom.Length is not (262144 or 524288 or 1048576)) return null;
        bool full = rom.Length == 1048576;
        var header = rom.Slice(full ? 524288 + 8 : 8, 8);
        if ((full && header.StartsWith("CSFL"u8)) || (rom.Length == 524288 && header.StartsWith("CSMI"u8)))
        {
            if (!full && header[4..].SequenceEqual("\0\u0001\0\0"u8))
                return new(path, CopperScreenRomKind.CopperStartMini, KickstartVersion.CopperStartMini, 0, 0, "CopperStart Mini (legacy)");
            if (header[4] >> 4 != 1)
                throw new NotSupportedException("Unsupported CopperStart identity format.");
            int major = header[4] & 15, minor = header[5];
            var date = new DateOnly(2020, 1, 1).AddDays(BinaryPrimitives.ReadUInt16BigEndian(header[6..]));
            return new(path, full ? CopperScreenRomKind.CopperStartFull : CopperScreenRomKind.CopperStartMini,
                full ? KickstartVersion.CopperStartFull : KickstartVersion.CopperStartMini, major, minor,
                FormattableString.Invariant($"CopperStart {(full ? "Full" : "Mini")} {major}.{minor} · {date:yyyy-MM-dd}"));
        }
        if (full) return null;

        // SHA-256 of decoded images. See docs/COPPERSTART_APP.md for the inventory.
        return IdentifyDigest(path, Convert.ToHexStringLower(SHA256.HashData(rom)));
    }

    internal static CopperScreenRomEntry? IdentifyDigest(string path, string digest) =>
        digest switch
        {
            "fafb349f6137eaac97aa54cef2251247d1770b8da90b41266682cf6a82fbe3ec" or
            "ee05862d8102a08436ac4056da7d549db31625c7d47b24dfb7b3c9a5c113ca53" =>
                new(path, CopperScreenRomKind.Kickstart, KickstartVersion.Kickstart13, 34, 5, "Kickstart 1.3 (34.5)", true),
            "d0b70e8a1772614b897f92c33cb299bed3fc8e3de488fc12f67f97fc2486eb79" =>
                new(path, CopperScreenRomKind.Kickstart, KickstartVersion.Kickstart20, 37, 175, "Kickstart 2.04 (37.175)", true),
            "8d57d6e9d976df42d91ff9d10a5eedaede1a00e3b4b34cad750ca5ff7229f28a" =>
                new(path, CopperScreenRomKind.Kickstart, KickstartVersion.Kickstart20, 37, 350, "Kickstart 2.05 (37.350)", true),
            "293beea59d7de4caab3e07223d66e844ad5268eb06a04f405b523a0a1543d64c" =>
                new(path, CopperScreenRomKind.Kickstart, KickstartVersion.Kickstart30, 39, 106, "A1200 Kickstart 3.0 (39.106)", true, KickstartTarget.A1200),
            "b859d9fb3d868a8328a4a363d44934eb1ee1c73955aa98576c7ffe3feed3d3ff" =>
                new(path, CopperScreenRomKind.Kickstart, KickstartVersion.Kickstart30, 39, 106, "Kickstart 3.0 (39.106)", true),
            "8c8a0cf04f91b88eaf0c4f1126041987067e2286a8ee590bdbae447a8000c5ee" =>
                new(path, CopperScreenRomKind.Kickstart, KickstartVersion.Kickstart31, 40, 63, "A500 family Kickstart 3.1 (40.63)", true, KickstartTarget.A500Family),
            "a591a46f69d02875e4ff6e8efe8c7e90b63e3ca41ca7cf5715bf7b3b9a25e241" =>
                new(path, CopperScreenRomKind.Kickstart, KickstartVersion.Kickstart31, 40, 68, "A4000 Kickstart 3.1 (40.68)", true, KickstartTarget.A4000),
            "6d43840d4099a74170ea0f0425b6257c3891ebcaa39c4d1840075a9ab22b5707" =>
                new(path, CopperScreenRomKind.Kickstart, KickstartVersion.Kickstart31, 40, 68, "A1200 Kickstart 3.1 (40.68)", true, KickstartTarget.A1200),
            "3586355514947b5ab48c8755dc004fab94f188b19e7bce491c8f9693499e830b" =>
                new(path, CopperScreenRomKind.Cd32, KickstartVersion.Kickstart31, 40, 60, "CD32 Kickstart 3.1 (40.60)", true),
            "d964826432559994ffe329f643fd4e42dbbff313362d9434945725d7119cae87" =>
                new(path, CopperScreenRomKind.Cd32Extended, KickstartVersion.Kickstart31, 40, 60, "CD32 extended (40.60)", true),
            _ => null
        };

    internal static KickstartVersion IdentifyHeaderVersion(ReadOnlySpan<byte> rom)
    {
        if (rom.Length == 262144 && BinaryPrimitives.ReadUInt16BigEndian(rom[12..]) == 34)
            return KickstartVersion.Kickstart13;
        var major = rom.Length >= 16 ? BinaryPrimitives.ReadUInt16BigEndian(rom[12..]) : 0;
        if (rom.Length == 524288 && major == 37)
            return KickstartVersion.Kickstart20;
        if (rom.Length == 524288 && major == 39)
            return KickstartVersion.Kickstart30;
        if (rom.Length == 524288 && major == 40)
            return KickstartVersion.Kickstart31;
        throw new NotSupportedException("Choose a supported Kickstart ROM: 1.3, 2.x, 3.0, 3.1 or CopperStart Mini.");
    }
}
