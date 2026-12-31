using CarPulse.Core.Services;

namespace CarPulse.Core.Tests;

public class ChangelogTests
{
    [Fact]
    public void Parse_ExtractsVersionsAndBoldTitlesInOrder()
    {
        const string md = """
        # Changelog

        ## v3.9.4

        - **Version history:** Added What's New screen.
        - Plain note without bold lead.

        ## v3.9.3

        - **Auto-start:** Background Bluetooth wake.
        """;

        var entries = ChangelogParser.Parse(md);
        Assert.Equal(2, entries.Count);
        Assert.Equal("3.9.4", entries[0].Version);
        Assert.Equal(2, entries[0].Bullets.Count);
        Assert.Equal("Version history", entries[0].Bullets[0].Title);
        Assert.Equal("Added What's New screen.", entries[0].Bullets[0].Body);
        Assert.Equal(string.Empty, entries[0].Bullets[1].Title);
        Assert.Equal("Plain note without bold lead.", entries[0].Bullets[1].Body);
        Assert.Contains("• Version history: Added What's New screen.", entries[0].PlainText);
        Assert.Equal("3.9.3", entries[1].Version);
    }

    [Fact]
    public void FormatReleaseNotes_CleansMarkdownAndTruncatesGracefully()
    {
        const string raw = """
        ## What's Changed
        - **Better updates:** Shows **release notes** before updating.
        - Fixed refuel price default.
        """;

        var formatted = ChangelogParser.FormatReleaseNotes(raw);
        Assert.Contains("What's Changed", formatted);
        Assert.Contains("• Better updates: Shows release notes before updating.", formatted);
        Assert.DoesNotContain("**", formatted);
        Assert.DoesNotContain("##", formatted);
        Assert.Equal(string.Empty, ChangelogParser.FormatReleaseNotes("   "));
        Assert.EndsWith("…", ChangelogParser.FormatReleaseNotes(new string('a', 50), maxChars: 20));
    }

    [Fact]
    public void UpdateChecker_PreservesReleaseNotesFromGitHubJson()
    {
        const string json = """
        {
          "tag_name": "v3.9.4",
          "body": "- **Changelog:** View notes in Settings.",
          "html_url": "https://github.com/anujptl8/CarPulse/releases/tag/v3.9.4",
          "assets": [
            {
              "name": "CarPulse-v3.9.4-arm64.apk",
              "size": 12345678,
              "browser_download_url": "https://github.com/anujptl8/CarPulse/releases/download/v3.9.4/CarPulse-v3.9.4-arm64.apk"
            }
          ]
        }
        """;

        var u = AppUpdateChecker.FindLatestUpdateFromReleasesJson(json, "3.9.3", DateTime.UtcNow);
        Assert.NotNull(u);
        Assert.Equal("3.9.4", u.LatestVersion);
        Assert.Contains("Changelog", u.ReleaseNotes);
    }
}
