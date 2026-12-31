using System.Globalization;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>How a board names a PR: 'owner/name#42'. The one format the cards, session links and worktrees bind with, so a binding is one string compare.</summary>
public static partial class BoardPr
{
    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,99}/[A-Za-z0-9._-]{1,100}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RepoName { get; }

    /// <summary>The PR's name.</summary>
    /// <param name="repo">owner/name.</param>
    /// <param name="number">The PR number.</param>
    /// <returns>'owner/name#42', the repo in lower case (GitHub names are case-insensitive).</returns>
    public static string Format(string repo, int number)
    {
        ArgumentNullException.ThrowIfNull(repo);
        return string.Create(CultureInfo.InvariantCulture, $"{repo.ToLowerInvariant()}#{number}");
    }

    /// <summary>Reads 'owner/name#42'.</summary>
    /// <param name="text">The name.</param>
    /// <param name="repo">owner/name, in lower case.</param>
    /// <param name="number">The PR number.</param>
    /// <returns>True when the text is a PR name with a positive number.</returns>
    public static bool TryParse(string? text, out string repo, out int number)
    {
        repo = string.Empty;
        number = 0;
        var hash = text?.LastIndexOf('#') ?? -1;
        if (text is null || hash <= 0 || !RepoName.IsMatch(text.AsSpan(0, hash))
            || !int.TryParse(text.AsSpan(hash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out number) || number <= 0)
        {
            number = 0;
            return false;
        }

        repo = text[..hash].ToLowerInvariant();
        return true;
    }
}
