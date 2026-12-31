using System.Text.RegularExpressions;

namespace CarPulse.Core.Services;

public sealed record ChangelogBullet(string Title, string Body);

public sealed record ChangelogEntry(string Version, List<ChangelogBullet> Bullets, string PlainText);

/// <summary>
/// Parses bundled CHANGELOG.md and cleans GitHub release-note markdown for in-app display.
/// </summary>
public static class ChangelogParser
{
    private static readonly Regex HeadingRegex = new(@"^##\s+v?(\d+(?:\.\d+){1,3})\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex BoldLeadRegex = new(@"^\*\*(.+?)\*\*:?\s*(.*)$", RegexOptions.Compiled);
    private static readonly Regex BoldInlineRegex = new(@"\*\*(.+?)\*\*", RegexOptions.Compiled);

    public static List<ChangelogEntry> Parse(string? markdown)
    {
        var entries = new List<ChangelogEntry>();
        if (string.IsNullOrWhiteSpace(markdown)) return entries;

        string? currentVersion = null;
        List<ChangelogBullet>? currentBullets = null;

        void Flush()
        {
            if (currentVersion != null && currentBullets is { Count: > 0 })
            {
                var plain = string.Join("\n", currentBullets.Select(b =>
                    string.IsNullOrWhiteSpace(b.Title) ? $"• {b.Body}" : $"• {b.Title}: {b.Body}"));
                entries.Add(new ChangelogEntry(currentVersion, currentBullets, plain));
            }
        }

        foreach (var rawLine in markdown.Split(['\r', '\n'], StringSplitOptions.None))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(line)) continue;

            var hm = HeadingRegex.Match(line);
            if (hm.Success)
            {
                Flush();
                currentVersion = hm.Groups[1].Value.Trim();
                currentBullets = [];
                continue;
            }

            if (currentBullets == null) continue;
            if (line.StartsWith("- ") || line.StartsWith("* ") || line.StartsWith("• "))
                line = line[2..].Trim();
            else if (line.StartsWith('#'))
                continue;

            var bm = BoldLeadRegex.Match(line);
            if (bm.Success)
            {
                var title = bm.Groups[1].Value.Trim().TrimEnd(':');
                var body = StripBold(bm.Groups[2].Value.Trim());
                currentBullets.Add(new ChangelogBullet(title, body));
            }
            else
            {
                currentBullets.Add(new ChangelogBullet(string.Empty, StripBold(line)));
            }
        }

        Flush();
        return entries;
    }

    public static string FormatReleaseNotes(string? rawMarkdown, int maxChars = 1200)
    {
        if (string.IsNullOrWhiteSpace(rawMarkdown)) return string.Empty;
        var lines = new List<string>();
        foreach (var rawLine in rawMarkdown.Split(['\r', '\n'], StringSplitOptions.None))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (line.StartsWith("### ") || line.StartsWith("## ") || line.StartsWith("# "))
            {
                var h = StripBold(line.TrimStart('#', ' '));
                if (!string.IsNullOrWhiteSpace(h))
                    lines.Add(h);
                continue;
            }
            if (line.StartsWith("- ") || line.StartsWith("* "))
                lines.Add($"• {StripBold(line[2..].Trim())}");
            else
                lines.Add(StripBold(line));
        }

        var text = string.Join("\n", lines).Trim();
        if (maxChars > 0 && text.Length > maxChars)
            text = text[..maxChars].TrimEnd() + "…";
        return text;
    }

    private static string StripBold(string s) => BoldInlineRegex.Replace(s, "$1");
}
