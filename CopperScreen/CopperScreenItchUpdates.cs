using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CopperScreen;

internal sealed class CopperScreenItchUpdates
{
    private const string ProjectUrlPattern = @"\Ahttps://(?<owner>[a-z0-9][a-z0-9-]*)\.itch\.io/(?<project>[a-z0-9][a-z0-9-]*)/?\z";
    private const string Channel = "windows-x64";

    internal static CopperScreenItchUpdates? Configured { get; } = FromProjectUrl(
        typeof(CopperScreenItchUpdates).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == "CopperScreen.ItchProjectUrl")?.Value);

    private CopperScreenItchUpdates(Uri projectPage, Uri versionEndpoint)
    {
        ProjectPage = projectPage;
        VersionEndpoint = versionEndpoint;
    }

    internal Uri ProjectPage { get; }
    private Uri VersionEndpoint { get; }

    internal static CopperScreenItchUpdates? FromProjectUrl(string? projectUrl)
    {
        if (string.IsNullOrEmpty(projectUrl)) return null;
        var match = Regex.Match(projectUrl, ProjectUrlPattern, RegexOptions.CultureInvariant);
        if (!match.Success || !Uri.TryCreate(projectUrl, UriKind.Absolute, out var page)) return null;
        var target = match.Groups["owner"].Value + "/" + match.Groups["project"].Value;
        var endpoint = new Uri($"https://api.itch.io/wharf/latest?target={Uri.EscapeDataString(target)}&channel_name={Channel}");
        return new CopperScreenItchUpdates(page, endpoint);
    }

    internal async Task<Version?> CheckAsync(HttpClient client, Version installed, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(VersionEndpoint, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var payload = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
        if (payload.RootElement.ValueKind != JsonValueKind.Object ||
            !payload.RootElement.TryGetProperty("latest", out var latest) ||
            latest.ValueKind != JsonValueKind.String ||
            !Version.TryParse(latest.GetString(), out var version))
            throw new InvalidDataException("itch.io did not return a numeric release version.");

        return Normalize(version) > Normalize(installed) ? version : null;
    }

    private static Version Normalize(Version version)
        => new(version.Major, version.Minor, Math.Max(version.Build, 0), Math.Max(version.Revision, 0));
}
