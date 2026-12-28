using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>A search of the queue (issue 2980): words, and "repo:", "author:", "label:", "is:draft". Every part must match; it reads the rows already listed.</summary>
internal static class ReviewQuery
{
    internal static bool Matches(ReviewRowViewModel row, string query, string? login) =>
        query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).All(part => MatchesPart(row, part, login));

    /// <summary>The pull request a pasted link or "owner/name#42" names.</summary>
    internal static bool TryLink(string text, out string repo, out int number)
    {
        (repo, number) = (string.Empty, 0);
        var trimmed = text.Trim();
        var parts = Uri.TryCreate(trimmed, UriKind.Absolute, out var url) && url.Scheme.StartsWith("http", StringComparison.Ordinal)
            ? url.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries)
            : trimmed.Split(['/', '#'], 4) is [var owner, var name, var last] ? [owner, name, "pull", last] : [];
        if (parts is not [var first, var second, "pull", var digits, ..] || !int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var found) || found <= 0)
        {
            return false;
        }

        (repo, number) = (first + "/" + second, found);
        return true;
    }

    private static bool MatchesPart(ReviewRowViewModel row, string part, string? login)
    {
        if (string.Equals(part, "is:draft", StringComparison.OrdinalIgnoreCase))
        {
            return row.IsDraft;
        }

        var at = part.IndexOf(':', StringComparison.Ordinal);
        var (key, value) = at > 0 ? (part[..at].ToUpperInvariant(), part[(at + 1)..]) : (string.Empty, part);
        return key switch
        {
            "REPO" => Has(row.Repo, value),
            "AUTHOR" => Has(row.Login, string.Equals(value, "@me", StringComparison.OrdinalIgnoreCase) ? login ?? value : value),
            "LABEL" => row.LabelNames.Any(l => Has(l, value)),
            _ => Has(row.Title, part) || Has(row.Ref, part) || Has(row.Login, part),
        };
    }

    private static bool Has(string text, string part) => text.Contains(part, StringComparison.OrdinalIgnoreCase);
}
