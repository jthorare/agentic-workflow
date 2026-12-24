using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The card a write about an issue lands on (issue 5983). A card made by hand from an issue key and the same issue from Linear have different sources, so different ids: after
/// the id comes the card that already stands for the Linear issue, then the board's card with the issue's key. The card keeps its own id. Only a Linear issue and the source
/// 'issue:&lt;KEY&gt;' (the add box, 'session bind') are about the key; any other local key is its own piece of work.
/// </summary>
internal static class BoardCardStanding
{
    private const string IssuePrefix = "issue:";

    /// <summary>The id of the card that stands for <paramref name="source"/> on <paramref name="board"/>; the id derived from the source when the board has none yet.</summary>
    internal static async ValueTask<Result<BoardCardId>> Of(IViewReader views, BoardId board, BoardCardSource source, string? issueKey, CancellationToken cancellationToken)
    {
        var derived = BoardCardIds.For(board, source);
        var key = issueKey?.Trim();
        if (!IsAboutAnIssue(source, key))
        {
            return derived;
        }

        var own = await views.Get<BoardCardRow>(ViewNames.BoardCards, derived.Value, cancellationToken).ConfigureAwait(false);
        if (own.IsError || own.Value is not null)
        {
            return own.IsError ? own.Error : derived;
        }

        var found = await Other(views, board, source, key, cancellationToken).ConfigureAwait(false);
        return found.IsError ? found.Error : found.Value ?? derived;
    }

    private static bool IsAboutAnIssue(BoardCardSource source, string? key) =>
        source.Kind == BoardCardSource.Linear || (key is not null && source.Same(BoardCardIds.Local(IssuePrefix + key.ToUpperInvariant())));

    // the card another source made for the issue, or null
    private static async ValueTask<Result<BoardCardId?>> Other(IViewReader views, BoardId board, BoardCardSource source, string? key, CancellationToken cancellationToken)
    {
        var linear = source.Kind == BoardCardSource.Linear;

        // why: the Linear id wins once it is known: an issue that moved teams has another key and the same id
        if (linear)
        {
            var named = await Named(views, board, source, cancellationToken).ConfigureAwait(false);
            if (named.IsError || named.Value is not null)
            {
                return named;
            }
        }

        if (key is null)
        {
            return Results.Success<BoardCardId?>(value: null);
        }

        var rows = await views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.Board, board.Value, cancellationToken).ConfigureAwait(false);
        return rows.IsError
            ? rows.Error
            : await Oldest(views, rows.Value.Where(c => string.Equals(c.IssueKey?.Trim(), key, StringComparison.OrdinalIgnoreCase)), linear, cancellationToken).ConfigureAwait(false);
    }

    // the board's card a sync recorded this Linear issue on
    private static async ValueTask<Result<BoardCardId?>> Named(IViewReader views, BoardId board, BoardCardSource source, CancellationToken cancellationToken)
    {
        var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Target, BoardCardTarget.OfSource(source.Identity), cancellationToken).ConfigureAwait(false);
        return lines.IsError ? lines.Error : Results.Success(lines.Value.FirstOrDefault(l => l.Board == board && l.IsHold())?.Card);
    }

    // a card on the board before a removed one, before an archived one; of those the card that was added first
    private static async ValueTask<Result<BoardCardId?>> Oldest(IViewReader views, IEnumerable<BoardCardRow> cards, bool linear, CancellationToken cancellationToken)
    {
        BoardCardRow? best = null;
        var bestOrder = (Rank: int.MaxValue, Added: long.MaxValue);
        foreach (var card in cards)
        {
            var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, cancellationToken).ConfigureAwait(false);
            if (lines.IsError)
            {
                return lines.Error;
            }

            var order = (Rank: Rank(card), Added: lines.Value.Count == 0 ? 0 : lines.Value.Min(static l => l.Sequence));
            if (!(linear && IsAnotherIssues(card, lines.Value)) && order.CompareTo(bestOrder) < 0)
            {
                (best, bestOrder) = (card, order);
            }
        }

        return Results.Success(best?.Id);
    }

    private static int Rank(BoardCardRow card) => card.Removed ? 1 : card.Archived ? 2 : 0;

    // why: a card of another Linear issue is that issue's card, whatever key it shows
    private static bool IsAnotherIssues(BoardCardRow card, IReadOnlyList<BoardCardHistoryRow> lines) =>
        card.Source?.Kind == BoardCardSource.Linear
        || lines.Any(static l => l.IsHold() && l.Target?.StartsWith(BoardCardTarget.SourceWord + ":", StringComparison.Ordinal) == true);
}
