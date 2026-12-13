using CopperPad;
using System.Security.Cryptography;
using System.Text;

namespace CopperScreen;

internal static class CopperScreenGamepadInput
{
	private const double StickThreshold = 0.5;

	private const string IdPrefix = "gamepad-v2-";
	private const int DigestLength = 32;

	internal static string CreateProfileId(string controllerId, int vendor = 0, int product = 0)
	{
		// A provider path can be reused by an entirely different model (e.g.
		// hidraw numbers). Never store the raw path or a runtime string hash.
		var digest = SHA256.HashData(Encoding.UTF8.GetBytes(controllerId));
		var key = IdPrefix + Convert.ToHexStringLower(digest.AsSpan(0, DigestLength / 2));
		return vendor is > 0 and <= 65535 && product is >= 0 and <= 65535
			? $"{key}-{vendor:x4}{product:x4}" : key;
	}

	private static string? Model(string id) =>
		id.Length == IdPrefix.Length + DigestLength + 9 && id.StartsWith(IdPrefix, StringComparison.Ordinal) &&
		id[^9] == '-' && id.AsSpan(^8).IndexOfAnyExcept("0123456789abcdef".AsSpan()) < 0
			? id[^8..] : null;

	internal static string ChoiceLabel(string id, string name) =>
		id.StartsWith(IdPrefix, StringComparison.Ordinal) && id.Length >= IdPrefix.Length + DigestLength
			? name + " · " + id.Substring(IdPrefix.Length, 6).ToUpperInvariant() : name;

	internal static CopperScreenInputOptions Reconnect(CopperScreenInputOptions input,
		IReadOnlyList<CopperScreenControllerProfile> connected)
	{
		var profiles = input.ControllerProfiles.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
		var port1 = input.Port1ProfileId;
		var port2 = input.Port2ProfileId;
		foreach (var device in connected)
		{
			if (profiles.ContainsKey(device.Id)) continue;
			var match = PreviousProfile(device);
			if (match != null && profiles.Remove(match.Id))
			{
				if (port1 == match.Id) port1 = device.Id;
				if (port2 == match.Id) port2 = device.Id;
				profiles.Add(device.Id, match with { Id = device.Id });
			}
			else profiles.Add(device.Id, device);
		}
		return CopperScreenInputOptions.Create(port1, port2, profiles.Values);

		CopperScreenControllerProfile? PreviousProfile(CopperScreenControllerProfile device)
		{
			// Compare the entire original list. Removing one match cannot make
			// the next device appear unique just because it enumerated last.
			if (Model(device.Id) is { } model)
			{
				if (profiles.TryGetValue(device.Id[..^9], out var untyped) &&
					untyped.Kind == CopperScreenControllerKind.Gamepad && untyped.DisplayName == device.DisplayName)
					return untyped;
				var saved = input.ControllerProfiles.Where(p => p.Kind == CopperScreenControllerKind.Gamepad &&
					Model(p.Id) == model).Take(2).ToArray();
				if (saved.Length != 0)
					return saved.Length == 1 && connected.Count(p => Model(p.Id) == model) == 1 ? saved[0] : null;
			}
			// Pre-v2 IDs were randomized per process. Recover only a unique
			// assigned profile. Ambiguous devices use the assignment prompt.
			if (connected.Count(p => p.DisplayName == device.DisplayName) != 1) return null;
			var legacy = input.ControllerProfiles.Where(p => p.Kind == CopperScreenControllerKind.Gamepad &&
				p.Id.StartsWith("gamepad-", StringComparison.Ordinal) && p.Id.Length == 16 &&
				p.Id.AsSpan(8).IndexOfAnyExcept("0123456789abcdef".AsSpan()) < 0 &&
				p.DisplayName == device.DisplayName && (p.Id == input.Port1ProfileId || p.Id == input.Port2ProfileId))
				.Take(2).ToArray();
			return legacy.Length == 1 ? legacy[0] : null;
		}
	}

	internal static CopperScreenControllerProfile CreateProfile(CopperControllerInfo info)
		=> new(
			CreateProfileId(info.Id, info.VendorId, info.ProductId),
			string.IsNullOrWhiteSpace(info.DisplayName) ? "Gamepad" : info.DisplayName,
			CopperScreenControllerKind.Gamepad,
			CopperScreenJoystickKeyMap.Empty);

	internal static bool IsJoystickController(CopperControllerInfo info)
		=> info.IsConnected &&
			!IsUnknownHidPlaceholder(info.DisplayName) &&
			info.MappingSource != ControllerMappingSource.None &&
			HasGamepadProfile(info.SupportedProfiles);

	private static bool HasGamepadProfile(IReadOnlySet<ControllerProfileKind> profiles)
		=> profiles.Contains(ControllerProfileKind.StandardGamepad) ||
			profiles.Contains(ControllerProfileKind.ExtendedGamepad);

	private static bool IsUnknownHidPlaceholder(string displayName)
		=> displayName.StartsWith("Unknown HID", StringComparison.OrdinalIgnoreCase);

	internal static bool TryFindControllerIdForProfile(
		string profileId,
		IReadOnlyDictionary<string, string> profileIdsByControllerId,
		out string controllerId)
	{
		foreach (var item in profileIdsByControllerId)
		{
			if (string.Equals(item.Value, profileId, StringComparison.OrdinalIgnoreCase))
			{
				controllerId = item.Key;
				return true;
			}
		}

		controllerId = string.Empty;
		return false;
	}

	internal static CopperScreenJoystickActions GetActions(CopperControllerSnapshot snapshot)
		=> CopperScreenGamepadMap.Standard.GetActions(snapshot);

	internal static bool TryGetAssignmentPort(CopperControllerSnapshot snapshot, out int port)
	{
		port = 0;
		if (!snapshot.IsConnected ||
			IsUnknownHidPlaceholder(snapshot.DisplayName) ||
			snapshot.MappingSource == ControllerMappingSource.None ||
			!HasGamepadProfile(snapshot.SupportedProfiles))
		{
			return false;
		}

		var x = snapshot.GetAxis(ControllerElement.LeftStickX);
		var left = snapshot.IsPressed(ControllerElement.DPadLeft) || x < -StickThreshold;
		var right = snapshot.IsPressed(ControllerElement.DPadRight) || x > StickThreshold;
		if (left == right)
		{
			return false;
		}

		port = left ? 1 : 2;
		return true;
	}
}
