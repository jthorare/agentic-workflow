using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Core.Boards;

/// <summary>Pure grouping of cards already on a board under their stable Linear project key (issue 5253).</summary>
public static class BoardProjectGrouper
{
    private static readonly string[] _done = ["Done", "Merged", "Shipped", "Closed"];
    /// <summary>Stored Linear project data older than this window is flagged stale.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(30);

    /// <summary>Groups cards already on <paramref name="board"/> by stable project key with an ungrouped section and reconciled counts.</summary>
    public static ComposedBoard Apply(ComposedBoard board, IReadOnlyDictionary<BoardCardId, string> cardProjects, IReadOnlyDictionary<string, LinearProjectFact> projectFacts, ProjectSourceFreshness? linearFreshness, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(cardProjects);
        ArgumentNullException.ThrowIfNull(projectFacts);
        string KeyOf(BoardCardRow card) => cardProjects.TryGetValue(card.Id, out var k) && !string.IsNullOrWhiteSpace(k) ? k : string.Empty;
        var byKey = board.Cards.ToLookup(c => KeyOf(c.Card), StringComparer.Ordinal);
        var finished = (board.Finished ?? []).ToLookup(KeyOf, StringComparer.Ordinal);
        var keys = byKey.Select(static g => g.Key).Union(finished.Select(static g => g.Key), StringComparer.Ordinal).Where(static k => k.Length > 0);
        List<BoardProjectGroup> groups =
        [
            .. keys.OrderBy(k => projectFacts.TryGetValue(k, out var f) ? f.Title : k, StringComparer.OrdinalIgnoreCase).ThenBy(static k => k, StringComparer.Ordinal)
                .Select(k => WithFinished(BuildGroup(k, projectFacts.GetValueOrDefault(k), [.. byKey[k]], [], []), [.. finished[k]])),
        ];
        if (Ungrouped(board, [.. byKey[string.Empty]], [.. finished[string.Empty]]) is { } rest)
        {
            groups.Add(rest);
        }

        var (stale, reason) = Staleness(board, cardProjects, linearFreshness, now);
        return board with { ProjectGroups = new BoardProjectGrouping(groups, stale, linearFreshness, reason) };
    }

    // null when every card has a project
    private static BoardProjectGroup? Ungrouped(ComposedBoard board, IReadOnlyList<BoardCardView> cards, IReadOnlyList<BoardCardRow> finished)
    {
        var sessionOnly = board.SessionOnly ?? [];
        return cards.Count == 0 && finished.Count == 0 && board.PrOnly.Count == 0 && sessionOnly.Count == 0
            ? null
            : WithFinished(BuildGroup(key: null, fact: null, cards, board.PrOnly, sessionOnly), finished);
    }

    private static BoardProjectGroup BuildGroup(string? key, LinearProjectFact? fact, IReadOnlyList<BoardCardView> cards, IReadOnlyList<BoardPrOnlyCard> prOnly, IReadOnlyList<BoardSessionOnlyCard> sessionOnly)
    {
        var done = cards.Count(static c => IsDone(c.Card.Column));
        var sDone = sessionOnly.Count(static s => IsDone(s.Column));
        var merged = cards.Count(static c => IsDone(c.Card.Column) && HasPr(c));
        var gaps = cards.Count(static c => !IsDone(c.Card.Column) && IsGap(c)) + prOnly.Count(static p => p.Pr.Ci == ReviewCi.Fail || p.Pr.Conflict == true);
        var blocked = cards.SelectMany(static c => c.Decisions ?? []).Select(static d => d.Value).Distinct(StringComparer.Ordinal).Count();
        return new BoardProjectGroup(key, fact?.Title, [.. cards.Select(static c => c.Card.Id)], [.. prOnly.Select(static p => p.Pr.Pr)], cards.Count - done + prOnly.Count + sessionOnly.Count - sDone, done + sDone, merged, blocked, gaps, fact?.OpenIssues, fact?.Url, sessionOnly.Count > 0 ? [.. sessionOnly.Select(static s => s.Key)] : null);
    }

    // why: a finished card is off the columns but still this project's done work; without it the done count falls when cleanup archives it
    private static BoardProjectGroup WithFinished(BoardProjectGroup group, IReadOnlyList<BoardCardRow> finished) =>
        group with { DoneCards = group.DoneCards + finished.Count, MergedPrs = group.MergedPrs + finished.Count(static c => !string.IsNullOrWhiteSpace(c.PrimaryPr)) };

    private static (bool Stale, string? Reason) Staleness(ComposedBoard board, IReadOnlyDictionary<BoardCardId, string> cardProjects, ProjectSourceFreshness? linear, DateTimeOffset now) =>
        linear is null ? (ExpectsLinear(board, cardProjects) ? (true, "Linear project data unavailable") : (false, null))
        : !linear.Usable || linear.LastCode is { Length: > 0 } ? (true, linear.LastCode is { Length: > 0 } code ? $"Linear sync failing ({code})" : "Linear project sync incomplete")
        : linear.LastSync is not { } synced ? (true, "Linear project data has not synced yet")
        : now - synced > StaleAfter ? (true, "Linear project data is stale") : (false, null);

    private static bool ExpectsLinear(ComposedBoard board, IReadOnlyDictionary<BoardCardId, string> cardProjects) => board.Board.ProjectKey is not null || cardProjects.Count > 0 || board.Cards.Any(static c => string.Equals(c.Card.Source?.Kind, BoardCardSource.Linear, StringComparison.Ordinal) || (!string.IsNullOrWhiteSpace(c.Card.IssueKey) && !c.Card.IssueKey.StartsWith("GH-", StringComparison.OrdinalIgnoreCase)));
    private static bool HasPr(BoardCardView c) => !string.IsNullOrWhiteSpace(c.Card.PrimaryPr) || c.Pr is not null;
    private static bool IsGap(BoardCardView c) => c.Pr?.Ci == ReviewCi.Fail || c.Pr?.Conflict == true || string.Equals(c.LatestRun?.Status, "failed", StringComparison.Ordinal);
    private static bool IsDone(string column) => _done.Contains(column, StringComparer.OrdinalIgnoreCase);
}
