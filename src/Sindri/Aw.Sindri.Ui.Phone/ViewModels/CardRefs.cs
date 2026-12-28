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

    /// <summary>The web page of an issue on GitHub.</summary>
    /// <param name="reference">Its reference ('owner/name#42'), or null.</param>
    /// <returns>The page, or null for anything else, such as a Linear key.</returns>
    internal static Uri? GitHubIssue(string? reference) => BoardText.GitHubLink(reference, "issues");

    /// <summary>The terminal of a session.</summary>
    /// <param name="session">Its reference ('provider/id'), or null.</param>
    /// <returns>The terminal, or null.</returns>
    internal static WallTarget? Terminal(string? session) =>
        session?.IndexOf('/', StringComparison.Ordinal) is { } at and > 0 && at < session.Length - 1 ? new WallTarget(session[..at], session[(at + 1)..]) : null;
}
