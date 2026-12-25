namespace Aw.Kernel;

/// <summary>How a title that starts with its issue's number is cut, so the number is said once.</summary>
public static class IssueTitle
{
    private static readonly char[] _joiners = [' ', '\t', ':', '-', '\u2013', '\u2014', '\u00b7', '/'];

    /// <summary>The issue key as it is shown: a GitHub issue's 'GH-42' is '#42', any other key stays.</summary>
    /// <param name="issueKey">The issue key.</param>
    /// <returns>The tag.</returns>
    public static string Tag(string issueKey)
    {
        ArgumentNullException.ThrowIfNull(issueKey);
        return issueKey.StartsWith("GH-", StringComparison.OrdinalIgnoreCase) && issueKey.Length > 3 ? "#" + issueKey[3..] : issueKey;
    }

    /// <summary>The title around the number it starts with, after a leading "[tag]".</summary>
    /// <param name="title">The title.</param>
    /// <param name="issueKey">The issue key.</param>
    /// <returns>The "[tag] " before the number (or nothing) and the text after it (empty when the title is only the number); null when the title doesn't start with the key or its tag.</returns>
    public static (string Lead, string Rest)? Split(string title, string issueKey)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(issueKey);
        if (string.IsNullOrWhiteSpace(issueKey))
        {
            return null;
        }

        var close = title.StartsWith('[') ? title.IndexOf(']', StringComparison.Ordinal) : -1;
        var (lead, body) = close > 1 && close + 1 < title.Length ? (title[..(close + 1)] + " ", title[(close + 1)..].TrimStart()) : (string.Empty, title);
        return (Without(body, issueKey) ?? Without(body, Tag(issueKey))) is { } rest ? (lead, rest) : null;
    }

    // The text after the number it starts with, empty when it is only the number; null when it doesn't start with it.
    private static string? Without(string body, string number) =>
        body.StartsWith(number, StringComparison.OrdinalIgnoreCase) && (body.Length == number.Length || !char.IsLetterOrDigit(body[number.Length]))
            ? body[number.Length..].TrimStart(_joiners)
            : null;
}
