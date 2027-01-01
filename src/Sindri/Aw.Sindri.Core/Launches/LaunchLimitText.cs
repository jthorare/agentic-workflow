namespace Aw.Sindri.Core.Launches;

/// <summary>
/// Recognizes proxy-level usage-limit errors printed in a live agent terminal (issue 5696): when Claude Code runs behind a local proxy that disables
/// exhausted accounts, the pane prints <c lang="text">API Error: 400 unknown provider for model &lt;model&gt;</c> instead of an HTTP 429.
/// </summary>
public static class LaunchLimitText
{
    private const int RecentLines = 12;

    /// <summary>True when the bottom of the terminal tail shows a proxy-outage 400 error after the newest user prompt.</summary>
    /// <param name="tail">The captured terminal tail, or null.</param>
    /// <returns>True when a proxy-level usage-limit outage is shown.</returns>
    public static bool IsProxyLimit(string? tail)
    {
        if (string.IsNullOrWhiteSpace(tail))
        {
            return false;
        }

        var lines = tail.Split('\n');
        var seen = 0;
        for (var i = ScanStart(lines); i >= 0 && seen < RecentLines; i--)
        {
            var line = lines[i].Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (IsSubmittedPrompt(line))
            {
                return false;
            }

            if (MatchesProxyOutage(line))
            {
                return true;
            }

            seen++;
        }

        return false;
    }

    // why: Claude Code's bottom input box sits under a horizontal rule and often shows dim placeholder text like '❯ Try "..."', which plain text can't tell from typed text
    private static int ScanStart(string[] lines)
    {
        for (var i = lines.Length - 1; i >= 1; i--)
        {
            var line = lines[i].Trim();
            if (line.Length > 0 && line[0] == '❯' && IsRule(lines[i - 1].Trim()))
            {
                return i - 2;
            }
        }

        return lines.Length - 1;
    }

    private static bool IsRule(string line) => line.Length >= 4 && line.All(static c => c is '─' or '━' or '-');

    private static bool IsSubmittedPrompt(string line) =>
        line[0] == '❯' && line.Length > 1 && !string.IsNullOrWhiteSpace(line[1..]);

    private static bool MatchesProxyOutage(string line)
    {
        var clean = line.TrimStart(' ', '\t', '⎿', '⏺', '•', '✗', '!');
        return clean.StartsWith("API Error: 400", StringComparison.OrdinalIgnoreCase)
            && clean.Contains("unknown provider for model", StringComparison.OrdinalIgnoreCase);
    }
}
