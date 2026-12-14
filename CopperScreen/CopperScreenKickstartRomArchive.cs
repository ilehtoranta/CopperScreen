/*
 * Copyright (C) 2026 Ilkka Lehtoranta
 * SPDX-License-Identifier: MIT
 */

using System.IO.Compression;

namespace CopperScreen;

internal static class CopperScreenKickstartRomArchive
{
	private static readonly string[] RomExtensions = [".rom", ".bin", ".kick"];

	internal static byte[] ReadSelectedCopperStart(string path, KickstartVersion version, out CopperScreenRomEntry entry)
	{
		var bytes = ReadRomImage(path, CopperScreenKickstartSource.KickstartRom, version);
		var found = CopperScreenRomIdentity.IdentifyFirmware(path, bytes);
		if (found?.IsCopperStart != true || found.Version != version)
			throw new NotSupportedException("The selected CopperStart image has changed product. Choose the ROM again to update the machine.");
		entry = found;
		return bytes;
	}

	internal static byte[] ReadNativeRom(string path, KickstartVersion versionHint)
	{
		var rom = ReadRomImage(path, CopperScreenKickstartSource.KickstartRom, versionHint);
		_ = IdentifyNativeVersion(rom);
		return rom;
	}

	internal static byte[] ReadNativeRom(string path, CopperScreenKickstartSource source, KickstartVersion versionHint, bool a1200 = false)
		=> ReadNativeRom(path, versionHint);

	internal static KickstartVersion IdentifyNativeVersion(ReadOnlySpan<byte> rom)
	{
		return IdentifyNativeVersion(rom, out _);
	}

	internal static KickstartVersion IdentifyNativeVersion(ReadOnlySpan<byte> rom, out CopperScreenRomEntry? entry)
	{
		entry = CopperScreenRomIdentity.IdentifyFirmware("", rom);
		if (entry?.Kind == CopperScreenRomKind.CopperStartFull)
			throw new NotSupportedException("Select CopperStart Full through the CopperStart ROM setup.");
		return entry?.Version ?? CopperScreenRomIdentity.IdentifyHeaderVersion(rom);
	}

	public static byte[] ReadRomImage(
		string path,
		CopperScreenKickstartSource source,
		KickstartVersion version)
	{
		var specified = CopperScreenDiskImageArchive.TrySplitEntryPath(path, out var container, out var entryName);
		if (specified) path = container;
		if (!Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase))
			return NativeRomImage.Read(path);

		using var archive = ZipFile.OpenRead(path);
		var candidates = archive.Entries
			.Where(entry => !string.IsNullOrEmpty(entry.Name) && IsRomEntry(entry))
			.ToArray();
		if (candidates.Length == 0)
		{
			throw new InvalidOperationException("ZIP archive does not contain a Kickstart ROM image (.rom, .bin, or .kick).");
		}

		var selected = specified
			? candidates.SingleOrDefault(e => e.FullName.Replace('\\', '/').Equals(entryName.Replace('\\', '/'), StringComparison.Ordinal))
				?? throw new InvalidDataException($"The ROM entry {entryName} was not found in {path}.")
			: SelectEntry(path, candidates, source, version);
		if (selected == null)
		{
			throw new InvalidOperationException(
				"ZIP archive contains multiple equally suitable Kickstart ROM images; use an archive with one ROM image or pass an extracted ROM.");
		}

		return NativeRomImage.Read(path, selected);
	}

	private static ZipArchiveEntry? SelectEntry(
		string path,
		IReadOnlyList<ZipArchiveEntry> entries,
		CopperScreenKickstartSource source,
		KickstartVersion version)
	{
		// Prefer a verified match over archive naming, without probing unrelated
		// formats, explicitly selected entries or unbounded collections.
		if (source == CopperScreenKickstartSource.KickstartRom && entries.Count is > 1 and <= 128)
		{
			var matches = new List<ZipArchiveEntry>();
			foreach (var entry in entries)
			{
				if (entry.Length is not (262144 or 524288 or 262155 or 524299 or 1048576 or 1048587)) continue;
				try
				{
					var image = CopperScreenRomIdentity.IdentifyFirmware("", NativeRomImage.Read(path, entry));
					if (image?.Version == version && image.Target != KickstartTarget.A4000 &&
						image.Kind is CopperScreenRomKind.Kickstart or CopperScreenRomKind.CopperStartMini or CopperScreenRomKind.CopperStartFull)
						matches.Add(entry);
				}
				catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException)
				{
					// Another entry may be readable even if this one needs a missing key.
				}
			}
			if (matches.Count > 0) entries = matches;
		}
		var ranked = entries
			.Select(entry => (Entry: entry, Score: GetScore(entry, source, version)))
			.OrderByDescending(item => item.Score)
			.ThenBy(item => item.Entry.FullName, StringComparer.OrdinalIgnoreCase)
			.ToArray();

		return ranked.Length == 1 || ranked[0].Score > ranked[1].Score
			? ranked[0].Entry
			: null;
	}

	private static int GetScore(
		ZipArchiveEntry entry,
		CopperScreenKickstartSource source,
		KickstartVersion version)
	{
		var name = entry.FullName.Replace('\\', '/');
		var fileName = Path.GetFileNameWithoutExtension(name);
		var normalized = fileName.Replace("-", string.Empty).Replace("_", string.Empty).Replace(".", string.Empty);
		var score = 0;

		if (Path.GetExtension(entry.Name).Equals(".rom", StringComparison.OrdinalIgnoreCase))
		{
			score += 10;
		}

		if (normalized.Contains("kickstart", StringComparison.OrdinalIgnoreCase) ||
			normalized.Contains("kick", StringComparison.OrdinalIgnoreCase))
		{
			score += 20;
		}

		if (source == CopperScreenKickstartSource.DiagRom &&
			normalized.Contains("diagrom", StringComparison.OrdinalIgnoreCase))
		{
			score += 100;
		}

		var versionToken = version switch
		{
			KickstartVersion.Kickstart13 => new[] { "13", "130", "1.3" },
			KickstartVersion.Kickstart20 => new[] { "204", "2.04", "37.175", "205", "2.05", "37.350", "37.300", "20", "200", "2.0" },
			KickstartVersion.Kickstart30 => new[] { "30", "300", "3.0" },
			KickstartVersion.Kickstart31 => new[] { "31", "310", "3.1" },
			KickstartVersion.CopperStartMini => new[] { "copperstartmini" },
			KickstartVersion.CopperStartFull => new[] { "copperstartfull" },
			_ => Array.Empty<string>()
		};
		var versionName = version is KickstartVersion.CopperStartMini or KickstartVersion.CopperStartFull ? normalized : fileName;
		if (versionToken.Any(token => versionName.Contains(token, StringComparison.OrdinalIgnoreCase)))
		{
			score += 50;
		}
		// Prefer the supported A500+ release over another 2.0x ROM in a collection.
		// The selected bytes still have to pass the version/revision validation.
		if (version == KickstartVersion.Kickstart20 &&
			(normalized.Contains("204", StringComparison.OrdinalIgnoreCase) || normalized.Contains("37175", StringComparison.OrdinalIgnoreCase)))
			score += 50;

		return score;
	}

	private static bool IsRomEntry(ZipArchiveEntry entry)
		=> RomExtensions.Contains(Path.GetExtension(entry.Name), StringComparer.OrdinalIgnoreCase);
}
