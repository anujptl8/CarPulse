using CarPulse.Core.Services;

namespace CarPulse.Core.Tests;

public class AppUpdateTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void VersionParsingAndComparison_NormalizesSegmentsAndIgnoresRollingTags()
    {
        Assert.Equal(new Version(3, 2, 0, 0), AppUpdateChecker.ParseVersion("v3.2"));
        Assert.Equal(new Version(3, 1, 0, 0), AppUpdateChecker.ParseVersion("3.1.0"));
        Assert.Null(AppUpdateChecker.ParseVersion("latest"));
        Assert.Null(AppUpdateChecker.ParseVersion("v3.2-beta1"));
        Assert.Null(AppUpdateChecker.ParseVersion(""));

        Assert.True(AppUpdateChecker.IsNewerVersion("3.1.0", "3.2"));
        Assert.False(AppUpdateChecker.IsNewerVersion("3.2.0", "3.2"));
        Assert.False(AppUpdateChecker.IsNewerVersion("3.3.0", "3.2"));
        Assert.True(AppUpdateChecker.IsNewerVersion("3.2", "3.2.1"));
    }

    [Fact]
    public void ShouldCheckNow_And_ShouldShowPopup_EnforceClockHourAndPermanentPostpone()
    {
        var atTopOfHour = new DateTime(2026, 12, 25, 12, 0, 5, DateTimeKind.Local).ToUniversalTime();
        var sameHourLater = new DateTime(2026, 12, 25, 12, 59, 59, DateTimeKind.Local).ToUniversalTime();
        var prevHourEnd = new DateTime(2026, 12, 25, 11, 59, 59, DateTimeKind.Local).ToUniversalTime();
        var nextHourStart = new DateTime(2026, 12, 25, 13, 0, 0, DateTimeKind.Local).ToUniversalTime();

        Assert.True(AppUpdateChecker.ShouldCheckNow(null, atTopOfHour));
        Assert.False(AppUpdateChecker.ShouldCheckNow(atTopOfHour, sameHourLater));
        Assert.True(AppUpdateChecker.ShouldCheckNow(prevHourEnd, atTopOfHour));
        Assert.True(AppUpdateChecker.ShouldCheckNow(sameHourLater, nextHourStart));

        var update = new AvailableUpdate
        {
            CurrentVersion = "3.1.0",
            LatestVersion = "3.2",
            DownloadUrl = "https://github.com/anujptl8/CarPulse/releases/download/v3.2/CarPulse-v3.2-arm64.apk"
        };

        Assert.True(AppUpdateChecker.ShouldShowPopup(update, postponedUntilUtc: null, "3.1.0", atTopOfHour));
        var postponedUntil = atTopOfHour + AppUpdateChecker.PostponeDuration;
        Assert.False(AppUpdateChecker.ShouldShowPopup(update, postponedUntil, "3.1.0", atTopOfHour.AddHours(1)));
        Assert.False(AppUpdateChecker.ShouldShowBanner(update, postponedUntil, "3.1.0", atTopOfHour.AddHours(47)));
        Assert.True(AppUpdateChecker.ShouldShowPopup(update, postponedUntil, "3.1.0", atTopOfHour.AddDays(2)));
        Assert.True(AppUpdateChecker.ShouldShowBanner(update, postponedUntil, "3.1.0", atTopOfHour.AddDays(2).AddMinutes(1)));
        Assert.False(AppUpdateChecker.ShouldShowPopup(update, postponedUntilUtc: null, "3.2.0", atTopOfHour));
    }

    [Fact]
    public void FindLatestUpdate_SkipsRollingDraftPrereleaseAndUntrustedUrls()
    {
        var json = """
        [
          {
            "tag_name": "latest",
            "draft": false,
            "prerelease": false,
            "assets": [
              { "name": "CarPulse-arm64.apk", "size": 20318048, "browser_download_url": "https://github.com/anujptl8/CarPulse/releases/download/latest/CarPulse-arm64.apk" }
            ]
          },
          {
            "tag_name": "v4.0",
            "draft": true,
            "prerelease": false,
            "assets": [
              { "name": "CarPulse-v4.0-arm64.apk", "size": 100, "browser_download_url": "https://github.com/anujptl8/CarPulse/releases/download/v4.0/CarPulse-v4.0-arm64.apk" }
            ]
          },
          {
            "tag_name": "v3.9",
            "draft": false,
            "prerelease": true,
            "assets": [
              { "name": "CarPulse-v3.9-arm64.apk", "size": 100, "browser_download_url": "https://github.com/anujptl8/CarPulse/releases/download/v3.9/CarPulse-v3.9-arm64.apk" }
            ]
          },
          {
            "tag_name": "v3.5",
            "draft": false,
            "prerelease": false,
            "assets": [
              { "name": "CarPulse-v3.5-arm64.apk", "size": 100, "browser_download_url": "https://evil.example.com/CarPulse-v3.5-arm64.apk" }
            ]
          },
          {
            "tag_name": "v3.2",
            "draft": false,
            "prerelease": false,
            "html_url": "https://github.com/anujptl8/CarPulse/releases/tag/v3.2",
            "body": "Bug fixes",
            "assets": [
              { "name": "CarPulse-v3.2-x64.apk", "size": 1000, "browser_download_url": "https://github.com/anujptl8/CarPulse/releases/download/v3.2/CarPulse-v3.2-x64.apk" },
              { "name": "CarPulse-v3.2-arm64.apk", "size": 20043616, "browser_download_url": "https://github.com/anujptl8/CarPulse/releases/download/v3.2/CarPulse-v3.2-arm64.apk" },
              { "name": "CarPulse-v3.2-arm64.apk.sha256", "size": 90, "browser_download_url": "https://github.com/anujptl8/CarPulse/releases/download/v3.2/CarPulse-v3.2-arm64.apk.sha256" }
            ]
          }
        ]
        """;

        var found = AppUpdateChecker.FindLatestUpdateFromReleasesJson(json, "3.1.0", NowUtc);
        Assert.NotNull(found);
        Assert.Equal("3.2", found!.LatestVersion);
        Assert.Equal("CarPulse-v3.2-arm64.apk", found.AssetName);
        Assert.Equal(20043616, found.AssetSizeBytes);
        Assert.EndsWith(".sha256", found.Sha256Url);

        Assert.Null(AppUpdateChecker.FindLatestUpdateFromReleasesJson(json, "3.2.0", NowUtc));
    }

    [Fact]
    public void Helpers_ValidateSha256UrlAndFileName()
    {
        var hash = new string('A', 64);
        Assert.Equal(hash.ToLowerInvariant(), AppUpdateChecker.ParseExpectedSha256($"{hash}  CarPulse-v3.2-arm64.apk"));
        Assert.Null(AppUpdateChecker.ParseExpectedSha256("not-a-hash"));

        Assert.True(AppUpdateChecker.IsTrustedDownloadUrl("https://github.com/anujptl8/CarPulse/releases/download/v3.2/app.apk"));
        Assert.True(AppUpdateChecker.IsTrustedDownloadUrl("https://objects.githubusercontent.com/some/path"));
        Assert.False(AppUpdateChecker.IsTrustedDownloadUrl("http://github.com/anujptl8/CarPulse/releases/download/v3.2/app.apk"));
        Assert.False(AppUpdateChecker.IsTrustedDownloadUrl("https://example.com/app.apk"));

        Assert.Equal("CarPulse-v3.2.apk", AppUpdateChecker.SanitizeAssetFileName("../../CarPulse-v3.2.apk"));
        Assert.Equal("update.apk", AppUpdateChecker.SanitizeAssetFileName("update"));

        var u = new AvailableUpdate
        {
            CurrentVersion = "3.1.0",
            LatestVersion = "3.2",
            DownloadUrl = "https://github.com/anujptl8/CarPulse/releases/download/v3.2/CarPulse-v3.2-arm64.apk"
        };
        var roundTrip = AppUpdateChecker.DeserializeUpdate(AppUpdateChecker.SerializeUpdate(u));
        Assert.NotNull(roundTrip);
        Assert.Equal("3.2", roundTrip!.LatestVersion);
    }

    [Fact]
    public void FindLatestUpdate_ParsesSingleLatestReleaseObject()
    {
        var singleJson = """
        {
          "tag_name": "v3.7.1",
          "draft": false,
          "prerelease": false,
          "html_url": "https://github.com/anujptl8/CarPulse/releases/tag/v3.7.1",
          "body": "Fuel filter and instant update checks",
          "assets": [
            { "name": "CarPulse-v3.7.1-arm64.apk", "size": 21000000, "browser_download_url": "https://github.com/anujptl8/CarPulse/releases/download/v3.7.1/CarPulse-v3.7.1-arm64.apk" },
            { "name": "CarPulse-v3.7.1-arm64.apk.sha256", "size": 90, "browser_download_url": "https://github.com/anujptl8/CarPulse/releases/download/v3.7.1/CarPulse-v3.7.1-arm64.apk.sha256" }
          ]
        }
        """;

        var found = AppUpdateChecker.FindLatestUpdateFromReleasesJson(singleJson, "3.7.0", NowUtc);
        Assert.NotNull(found);
        Assert.Equal("3.7.1", found!.LatestVersion);
        Assert.Equal("CarPulse-v3.7.1-arm64.apk", found.AssetName);
        Assert.Null(AppUpdateChecker.FindLatestUpdateFromReleasesJson(singleJson, "3.7.1", NowUtc));
    }
}
