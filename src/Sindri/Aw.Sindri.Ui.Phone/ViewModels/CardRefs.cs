using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What a card's references point to. A reference comes from other people's data, so only a form that is known makes a link.</summary>
internal static class CardRefs
{
    /// <summary>The web page of a pull request.</summary>
    /// <param name="url">Its address as served, or null.</param>
    /// <param name="reference">Its reference ('owner/name#42'), or null.</param>
    /// <returns>The page, or null.</returns>
    internal static Uri? PullRequest(string? url, string? reference) => BoardText.HttpsLink(url) ?? BoardText.GitHubLink(reference, "pull");

    /// <summary>
    /// The web page of a card's issue on GitHub. The address is made from the board's repository. The card's key gives only the number: 'GH-34', or a full
    /// reference into that same repository.
    /// </summary>
    /// <param name="key">The card's issue key, or null.</param>
    /// <param name="repo">The board's repository ('owner/name'), or null.</param>
    /// <returns>The page, or null for another tracker's key, another repository and a board with none.</returns>
    internal static Uri? GitHubIssue(string? key, string? repo)
    {
        if (key is null || string.IsNullOrEmpty(repo))
        {
            return null;
        }

        var number = key.StartsWith("GH-", StringComparison.OrdinalIgnoreCase) ? key[3..]
            : key.StartsWith(repo + "#", StringComparison.OrdinalIgnoreCase) ? key[(repo.Length + 1)..]
            : null;
        return number is null ? null : BoardText.GitHubLink(repo + "#" + number, "issues");
    }

    /// <summary>Tells a key of GitHub from one that Linear is asked about.</summary>
    /// <param name="key">The card's issue key.</param>
    /// <returns>True for a key of GitHub.</returns>
    internal static bool IsOnGitHub(string key) => key.StartsWith("GH-", StringComparison.OrdinalIgnoreCase) || key.Contains('#', StringComparison.Ordinal);

    /// <summary>The terminal of a session.</summary>
    /// <param name="session">Its reference ('provider/id'), or null.</param>
    /// <returns>The terminal, or null.</returns>
    internal static WallTarget? Terminal(string? session) =>
        session?.IndexOf('/', StringComparison.Ordinal) is { } at and > 0 && at < session.Length - 1 ? new WallTarget(session[..at], session[(at + 1)..]) : null;
}
