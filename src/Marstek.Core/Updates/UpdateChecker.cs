using System.Net.Http.Headers;
using System.Text.Json;

namespace Marstek.Core.Updates;

/// <summary>A published release on GitHub.</summary>
/// <param name="Version">Parsed from the tag (v1.10.0 → 1.10.0).</param>
/// <param name="PageUrl">The release page (notes and downloads).</param>
/// <param name="InstallerUrl">Direct link to the .msi, if the release has one.</param>
public sealed record ReleaseInfo(Version Version, string Tag, string PageUrl, string? InstallerUrl);

/// <summary>Asks GitHub for the latest release of the app and compares it with the running version.</summary>
public sealed class UpdateChecker(string owner, string repository)
{
    private static readonly HttpClient Http = CreateClient();

    public string ReleasesPageUrl => $"https://github.com/{owner}/{repository}/releases";

    /// <summary>The latest release (drafts and pre-releases are skipped by GitHub), or null if its tag is not a version.</summary>
    /// <exception cref="HttpRequestException">No connection, no release, or GitHub refused the request.</exception>
    public async Task<ReleaseInfo?> GetLatestAsync(CancellationToken cancellationToken = default)
    {
        using var response = await Http.GetAsync(
            $"https://api.github.com/repos/{owner}/{repository}/releases/latest", cancellationToken);
        // 404: no published release yet, or the repository is private (anonymous requests can't see it).
        // Not "up to date": the check simply could not tell.
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            throw new HttpRequestException("no published release found on GitHub", null, response.StatusCode);

        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        return ParseRelease(json);
    }

    /// <summary>A newer release than <paramref name="current"/>, or null when the app is up to date.</summary>
    public async Task<ReleaseInfo?> FindNewerAsync(Version current, CancellationToken cancellationToken = default) =>
        await GetLatestAsync(cancellationToken) is { } latest && IsNewer(latest.Version, current) ? latest : null;

    /// <summary>Parses the JSON of GET /repos/{owner}/{repo}/releases/latest.</summary>
    public static ReleaseInfo? ParseRelease(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        if (!root.TryGetProperty("tag_name", out var tagElement) || tagElement.GetString() is not { } tag)
            return null;
        if (TryParseVersion(tag) is not { } version)
            return null;

        var page = root.TryGetProperty("html_url", out var html) ? html.GetString() : null;

        string? installer = null;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
                if (name is not null && name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)
                    && asset.TryGetProperty("browser_download_url", out var url))
                {
                    installer = url.GetString();
                    break;
                }
            }
        }

        return new ReleaseInfo(version, tag, page ?? "", installer);
    }

    /// <summary>"v1.10.0", "1.10", "V2.0.1-beta" → a version with build = 0 when missing; null if not a version.</summary>
    public static Version? TryParseVersion(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var text = tag.Trim().TrimStart('v', 'V');

        var suffix = text.IndexOfAny(['-', '+', ' ']);
        if (suffix >= 0) text = text[..suffix];

        return Version.TryParse(text, out var version) ? Normalize(version) : null;
    }

    /// <summary>Compares major.minor.build only: 1.9.0 and 1.9.0.0 are the same version.</summary>
    public static bool IsNewer(Version candidate, Version current) =>
        Normalize(candidate).CompareTo(Normalize(current)) > 0;

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        // GitHub rejects API requests without a User-Agent.
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MarstekMonitor", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }
}
