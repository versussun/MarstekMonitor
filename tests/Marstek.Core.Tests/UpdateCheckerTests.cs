using Marstek.Core.Updates;

namespace Marstek.Core.Tests;

public class UpdateCheckerTests
{
    [Theory]
    [InlineData("v1.10.0", "1.10.0")]
    [InlineData("1.9", "1.9.0")]
    [InlineData("V2.0.1-beta", "2.0.1")]
    [InlineData(" v3.1.4+abc ", "3.1.4")]
    public void Parses_tags(string tag, string expected) =>
        Assert.Equal(Version.Parse(expected), UpdateChecker.TryParseVersion(tag));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("v")]
    public void Rejects_non_versions(string? tag) => Assert.Null(UpdateChecker.TryParseVersion(tag));

    [Theory]
    [InlineData("1.10.0", "1.9.0", true)]  // numeric, not string comparison
    [InlineData("1.9.1", "1.9.0", true)]
    [InlineData("1.9.0", "1.9.0.0", false)] // the assembly version has four parts
    [InlineData("1.9.0", "1.10.0", false)]
    [InlineData("1.1.0", "1.9.0", false)]
    public void Compares_versions(string candidate, string current, bool newer) =>
        Assert.Equal(newer, UpdateChecker.IsNewer(Version.Parse(candidate), Version.Parse(current)));

    [Fact]
    public void Parses_release_json_and_picks_the_msi()
    {
        const string json = """
        {
          "tag_name": "v1.10.0",
          "html_url": "https://github.com/versussun/MarstekMonitor/releases/tag/v1.10.0",
          "assets": [
            { "name": "notes.txt", "browser_download_url": "https://example.com/notes.txt" },
            { "name": "MarstekMonitor-Setup-1.10.0.msi", "browser_download_url": "https://example.com/setup.msi" }
          ]
        }
        """;

        var release = UpdateChecker.ParseRelease(json);

        Assert.NotNull(release);
        Assert.Equal(new Version(1, 10, 0), release.Version);
        Assert.Equal("v1.10.0", release.Tag);
        Assert.Equal("https://github.com/versussun/MarstekMonitor/releases/tag/v1.10.0", release.PageUrl);
        Assert.Equal("https://example.com/setup.msi", release.InstallerUrl);
    }

    [Fact]
    public void Release_without_installer_or_version_tag()
    {
        Assert.Null(UpdateChecker.ParseRelease("""{ "tag_name": "nightly", "assets": [] }"""));

        var release = UpdateChecker.ParseRelease("""{ "tag_name": "v2.0.0", "html_url": "https://x" }""");
        Assert.NotNull(release);
        Assert.Null(release.InstallerUrl);
    }
}
