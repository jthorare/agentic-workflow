using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.BindAgent;

/// <summary>
/// Resolves or auto-creates a board card when an agent binds itself to a tracker issue key ('GH-5430', 'FRN-8949').
/// Uses an existing active card matching the issue key when present; otherwise upserts a card in In Progress using the
/// real tracker title (<see cref="IIssueTitleLookup"/>), the explicit <c lang="text">--title</c>, or a clean
/// tracker key fallback ('Issue #5430' / 'Issue FRN-8949') — never an agent harness title.
/// </summary>
internal sealed class BindAgentCardResolver(IViewReader views, IBoardCards cards, ISessionSnapshot snapshot, IIssueTitleLookup? issueLookup = null)
{
    internal async ValueTask<BoardCardId?> ResolveOrCreateAsync(BindCardLookup lookup, CancellationToken cancellationToken)
    {
        var boardsResult = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        if (boardsResult.IsError)
        {
            return null;
        }

        var activeBoards = boardsResult.Value.Where(static b => !b.Archived && b.Assignee is null).ToList();
        if (activeBoards.Count == 0)
        {
            return null;
        }

        var cardsResult = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        if (cardsResult.IsError)
        {
            return null;
        }

        var repo = ResolveRepo(lookup.Caller, lookup.Session);
        var matchingBoards = MatchingBoards(activeBoards, repo);
        if (FindExistingCard(cardsResult.Value, matchingBoards, activeBoards, lookup.IssueKey) is { } existing)
        {
            return existing.Id;
        }

        var targetBoard = PickBoard(matchingBoards, activeBoards);
        if (targetBoard is null)
        {
            return null;
        }

        var (title, source) = await ResolveIssueMetadataAsync(lookup.IssueKey, lookup.ExplicitTitle, cancellationToken).ConfigureAwait(false);
        var column = ResolveInProgressColumn(targetBoard.Columns);
        var written = await cards.Upsert(new BoardCardUpsert(targetBoard.Id, source, title, lookup.IssueKey, column, lookup.PrimaryPr), cancellationToken).ConfigureAwait(false);
        return written.IsSuccess ? written.Value.Card.Id : null;
    }

    private string? ResolveRepo(CallerContext caller, SessionId session)
    {
        if (caller.Repo is { Value.Length: > 0 } callerRepo)
        {
            return callerRepo.Value;
        }

        var observed = snapshot.Current?.Sessions.FirstOrDefault(s => s.Ref.Id == session);
        return observed?.Repo?.Value;
    }

    private static List<BoardRow> MatchingBoards(IReadOnlyList<BoardRow> boards, string? repo) =>
        string.IsNullOrWhiteSpace(repo)
            ? []
            : [.. boards.Where(b => b.Repo is { Length: > 0 } r && MatchesRepo(repo, r))];

    private static bool MatchesRepo(string sessionRepo, string boardRepo)
    {
        if (string.Equals(sessionRepo, boardRepo, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var slash = boardRepo.LastIndexOf('/');
        return slash >= 0 && slash < boardRepo.Length - 1
            && string.Equals(sessionRepo, boardRepo[(slash + 1)..], StringComparison.OrdinalIgnoreCase);
    }

    private static string ResolveInProgressColumn(IReadOnlyList<string> columns) =>
        columns.FirstOrDefault(static c => string.Equals(c, BoardSessionOnlyCard.InProgress, StringComparison.OrdinalIgnoreCase))
        ?? (columns.Count > 0 ? columns[0] : BoardSessionOnlyCard.InProgress);

    private static BoardCardRow? FindExistingCard(IReadOnlyList<BoardCardRow> cards, List<BoardRow> preferredBoards, List<BoardRow> activeBoards, string issueKey)
    {
        var activeIds = activeBoards.Select(static b => b.Id).ToHashSet();
        var preferredIds = preferredBoards.Select(static b => b.Id).ToHashSet();
        // why: a removed card still stands for its issue, so a bind doesn't make a second one; a card on the board wins over it
        var matches = cards.Where(c => (!c.Archived || c.Removed) && activeIds.Contains(c.Board) && !string.IsNullOrWhiteSpace(c.IssueKey) && string.Equals(c.IssueKey.Trim(), issueKey, StringComparison.OrdinalIgnoreCase)).ToList();
        return matches.OrderBy(static c => c.Removed).ThenBy(c => preferredIds.Contains(c.Board) ? 0 : 1).FirstOrDefault();
    }

    private static BoardRow? PickBoard(List<BoardRow> matchingBoards, List<BoardRow> allBoards)
    {
        if (matchingBoards.Count > 0)
        {
            return matchingBoards.FirstOrDefault(static b => !b.Id.Value.StartsWith("repo:", StringComparison.Ordinal))
                ?? matchingBoards[0];
        }

        return allBoards.Count == 1 ? allBoards[0] : null;
    }

    private async ValueTask<(string Title, BoardCardSource Source)> ResolveIssueMetadataAsync(string issueKey, string? explicitTitle, CancellationToken cancellationToken)
    {
        if (issueLookup is not null && await issueLookup.Find(issueKey, cancellationToken).ConfigureAwait(false) is { } found)
        {
            return (found.Title, found.Source);
        }

        var localSource = BoardCardIds.Local("issue:" + issueKey.ToUpperInvariant());
        return !string.IsNullOrWhiteSpace(explicitTitle)
            ? (explicitTitle.Trim(), localSource)
            : (FallbackIssueTitle(issueKey), localSource);
    }

    private static string FallbackIssueTitle(string issueKey) =>
        issueKey.StartsWith("GH-", StringComparison.OrdinalIgnoreCase) && issueKey.Length > 3
            ? "Issue #" + issueKey[3..]
            : "Issue " + issueKey.ToUpperInvariant();
}
