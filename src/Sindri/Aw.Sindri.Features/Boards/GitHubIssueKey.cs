using System.Text.RegularExpressions;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The 'GH-&lt;number&gt;' key of a GitHub issue a person names (issue 5809). A key means an issue of the board's repo, so an issue URL of another repo gives none when the board names one.
/// </summary>
internal static partial class GitHubIssueKey
{
    /// <summary>The key of a title that starts with '#number' or with an issue URL, else null.</summary>
    internal static string? InTitle(string title, string? boardRepo)
    {
        var number = LeadingNumber.Match(title);
        return number.Success ? "GH-" + number.Groups["number"].Value : OfUrl(title.Split(' ', 2)[0], boardRepo);
    }

    /// <summary>The key of an issue URL, else null.</summary>
    internal static string? OfUrl(string reference, string? boardRepo) =>
        IssueUrl.Match(reference) is { Success: true } url && (boardRepo is null || string.Equals(url.Groups["repo"].Value, boardRepo, StringComparison.OrdinalIgnoreCase))
            ? "GH-" + url.Groups["number"].Value
            : null;

    /// <summary>The 'owner/name' of an issue URL, else null.</summary>
    internal static string? RepoOfUrl(string reference) => IssueUrl.Match(reference) is { Success: true } url ? url.Groups["repo"].Value : null;

    [GeneratedRegex(@"^#(?<number>\d{1,9})(?!\w)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LeadingNumber { get; }

    [GeneratedRegex(@"^https://github\.com/(?<repo>[\w.-]+/[\w.-]+)/issues/(?<number>\d{1,9})/?$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex IssueUrl { get; }
}
