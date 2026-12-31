using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>
/// Which live sessions belong to a board (issue 5537), the one rule the Rex Wall sync and the in-app Work -&gt; Wall share.
/// A default repo board (id 'repo:owner:name', no Linear project) holds every live session in its repo. A project-backed or custom board holds only the sessions
/// linked to one of its open cards: by the card itself, by the card's PR or by the card's issue key. A repo match alone never puts a session on such a board.
/// </summary>
public static class BoardSessionScope
{
    private const string RepoBoardPrefix = "repo:";

    /// <summary>True for a repo's default board: its id is 'repo:...' and no Linear project feeds it.</summary>
    public static bool IsDefaultRepoBoard(BoardRow board) =>
        board.ProjectKey is null && board.Id.Value.StartsWith(RepoBoardPrefix, StringComparison.Ordinal);

    /// <summary>The ids of the sessions linked to an open (not archived) card of <paramref name="board"/>.</summary>
    public static IReadOnlySet<string> LinkedSessions(BoardRow board, IReadOnlyList<BoardCardRow> cards, IReadOnlyList<SessionLinkRow> links)
    {
        var open = cards.Where(c => c.Board == board.Id && !c.Archived).ToList();
        var cardIds = open.Select(static c => c.Id).ToHashSet();
        var prs = open.Select(static c => c.PrimaryPr).OfType<string>().Select(NormalPr).ToHashSet(StringComparer.Ordinal);
        var issues = open.Select(static c => c.IssueKey).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        return links
            .Where(l => (l.Card is { } card && cardIds.Contains(card))
                || (l.PrimaryPr is { } pr && prs.Contains(NormalPr(pr)))
                || (l.IssueKey is { } key && issues.Contains(key)))
            .Select(static l => l.Session.Value)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Whether <paramref name="session"/> is on <paramref name="board"/>, given the sessions <see cref="LinkedSessions"/> found. <paramref name="clones"/> are the profile repos cloned from the board's repo, whatever their folders are called.</summary>
    public static bool Matches(ObservedSession session, BoardRow board, IReadOnlySet<string> linked, IReadOnlySet<string>? clones = null) =>
        linked.Contains(session.Ref.Id.Value)
        || (session.LaunchId is { } launch && linked.Contains(LaunchSessionName.For(launch)))
        || (IsDefaultRepoBoard(board) && (board.Repo is null || MatchesRepo(session.Repo?.Value, board.Repo, clones)));

    /// <summary>Whether a session's repo name is the board's repo ('owner/name'); a bare name matches the 'name' part, and case never matters.</summary>
    public static bool MatchesRepo(string? repoName, string boardRepo, IReadOnlySet<string>? clones = null) =>
        !string.IsNullOrWhiteSpace(repoName)
        && (string.Equals(repoName, boardRepo, StringComparison.OrdinalIgnoreCase)
            || boardRepo.EndsWith("/" + repoName, StringComparison.OrdinalIgnoreCase)
            || clones?.Contains(repoName) == true);

    /// <summary>A PR reference in its one canonical form (<c lang="text">owner/name#N</c>) when it parses, else as given.</summary>
    /// <param name="pr">The PR reference.</param>
    /// <returns>The canonical form.</returns>
    public static string NormalPr(string pr) => BoardPr.TryParse(pr, out var repo, out var number) ? BoardPr.Format(repo, number) : pr;
}
