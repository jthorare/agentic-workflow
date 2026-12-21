using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Reviews;

/// <summary>
/// Finds the Linear issue keys a PR names in its title, its body and its branch (#5525 R2). A Linear URL names its key outright, whatever the team.
/// A plain key ("ENG-12", or "eng-12" in a branch the way Linear builds it) counts only when its team is one the profile lists, as the record's own links do,
/// so "SHA-256" and "UTF-8" stay text.
/// </summary>
public static partial class LinearIssueLinks
{
    /// <summary>The keys, each once, in the order they were found.</summary>
    /// <param name="title">The PR title.</param>
    /// <param name="body">The PR body; null when it was not read.</param>
    /// <param name="branch">The head branch.</param>
    /// <param name="teams">The Linear team keys a plain key may name.</param>
    /// <returns>The upper-case keys.</returns>
    public static IReadOnlyList<string> Find(string? title, string? body, string? branch, IReadOnlyCollection<string> teams)
    {
        ArgumentNullException.ThrowIfNull(teams);
        var keys = new List<string>();
        foreach (var text in new[] { title, body })
        {
            if (!string.IsNullOrEmpty(text))
            {
                AddAll(keys, UrlKey.Matches(text), teams: null);
                AddAll(keys, PlainKey.Matches(text), teams);
            }
        }

        if (!string.IsNullOrEmpty(branch))
        {
            AddAll(keys, BranchKey.Matches(branch), teams);
        }

        return keys;
    }

    private static void AddAll(List<string> keys, MatchCollection matches, IReadOnlyCollection<string>? teams)
    {
        foreach (Match match in matches)
        {
            var team = match.Groups["team"].Value;
            if (teams is not null && !teams.Contains(team, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            var key = string.Concat(team.ToUpperInvariant(), "-", match.Groups["number"].Value);
            if (!keys.Contains(key, StringComparer.Ordinal))
            {
                keys.Add(key);
            }
        }
    }

    [GeneratedRegex(@"linear\.app/[\w-]+/issue/(?<team>[A-Za-z][A-Za-z0-9]{1,9})-(?<number>\d+)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UrlKey { get; }

    [GeneratedRegex(@"\b(?<team>[A-Z][A-Z0-9]{1,9})-(?<number>\d+)\b", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PlainKey { get; }

    [GeneratedRegex(@"(?<![A-Za-z0-9])(?<team>[A-Za-z][A-Za-z0-9]{1,9})-(?<number>\d+)(?![A-Za-z0-9])", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex BranchKey { get; }
}
