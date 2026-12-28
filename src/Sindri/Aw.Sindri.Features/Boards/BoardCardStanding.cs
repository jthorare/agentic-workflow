using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The card a write about an issue lands on (issue 5983). A card made by hand from an issue key and the same issue from Linear have different sources, so different ids. A card
/// stands for an issue when it came from Linear or from the source 'issue:&lt;KEY&gt;' (the add box, 'session bind'). A card that only shows the key, such as a review of it,
/// is its own piece of work. The card keeps its own id.
/// </summary>
internal static class BoardCardStanding
{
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

    /// <summary>Whether a Linear sync writes this card's title.</summary>
    internal static async ValueTask<Result<bool>> FollowsLinear(IViewReader views, BoardCardRow card, CancellationToken cancellationToken)
    {
        var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, cancellationToken).ConfigureAwait(false);
        return lines.IsError ? lines.Error : IsLinear(card, lines.Value);
    }

    /// <summary>Whether someone renamed this card.</summary>
    internal static async ValueTask<Result<bool>> WasRenamed(IViewReader views, BoardCardRow card, CancellationToken cancellationToken)
    {
        var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, cancellationToken).ConfigureAwait(false);
        return lines.IsError ? lines.Error : lines.Value.Any(static l => l.Change == BoardCardChange.Updated && string.Equals(l.Reason, BoardCardHistoryRow.RenameReason, StringComparison.Ordinal));
    }

    /// <summary>Whether the card stands for the issue it shows, as far as its own source tells.</summary>
    internal static bool OfIssue(BoardCardRow card) =>
        card.Source is { } source && IsAboutAnIssue(source, card.IssueKey?.Trim());

    private static bool IsAboutAnIssue(BoardCardSource source, string? key) =>
        source.Kind == BoardCardSource.Linear || (key is not null && source.Same(BoardCardIds.OfIssueKey(key)));

    // the card another source made for the issue, or null
    private static async ValueTask<Result<BoardCardId?>> Other(IViewReader views, BoardId board, BoardCardSource source, string? key, CancellationToken cancellationToken)
    {
        if (source.Kind != BoardCardSource.Linear)
        {
            return key is null ? Results.Success<BoardCardId?>(value: null) : await OfLinear(views, board, key, cancellationToken).ConfigureAwait(false);
        }

        // why: the Linear id wins once it is known: an issue that moved teams has another key and the same id
        var named = await Named(views, board, source, cancellationToken).ConfigureAwait(false);
        return named.IsError || named.Value is not null || key is null
            ? named
            : await FromTheKey(views, board, key, cancellationToken).ConfigureAwait(false);
    }

    // the board's card a sync recorded this Linear issue on
    private static async ValueTask<Result<BoardCardId?>> Named(IViewReader views, BoardId board, BoardCardSource source, CancellationToken cancellationToken)
    {
        var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Target, BoardCardTarget.OfSource(source.Identity), cancellationToken).ConfigureAwait(false);
        return lines.IsError ? lines.Error : Results.Success(lines.Value.FirstOrDefault(l => l.Board == board && l.IsHold())?.Card);
    }

    // the card made from the key, unless a sync recorded another Linear issue on it; one row by id, so a sync reads no board per issue
    private static async ValueTask<Result<BoardCardId?>> FromTheKey(IViewReader views, BoardId board, string key, CancellationToken cancellationToken)
    {
        var id = BoardCardIds.For(board, BoardCardIds.OfIssueKey(key));
        var card = await views.Get<BoardCardRow>(ViewNames.BoardCards, id.Value, cancellationToken).ConfigureAwait(false);
        if (card.IsError || card.Value is null)
        {
            return card.IsError ? card.Error : Results.Success<BoardCardId?>(value: null);
        }

        var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, id.Value, cancellationToken).ConfigureAwait(false);
        return lines.IsError ? lines.Error : Results.Success(Recorded(lines.Value) ? (BoardCardId?)null : id);
    }

    // the key's card among those a sync made or recorded an issue on: on the board before removed before archived, then the one added first
    private static async ValueTask<Result<BoardCardId?>> OfLinear(IViewReader views, BoardId board, string key, CancellationToken cancellationToken)
    {
        var rows = await views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.Board, board.Value, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        BoardCardRow? best = null;
        var bestOrder = (Rank: int.MaxValue, Added: long.MaxValue);
        foreach (var card in rows.Value.Where(c => string.Equals(c.IssueKey?.Trim(), key, StringComparison.OrdinalIgnoreCase)))
        {
            var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, cancellationToken).ConfigureAwait(false);
            if (lines.IsError)
            {
                return lines.Error;
            }

            var order = (Rank: PastedIssue.Rank(card), Added: lines.Value.Count == 0 ? 0 : lines.Value.Min(static l => l.Sequence));
            if (IsLinear(card, lines.Value) && order.CompareTo(bestOrder) < 0)
            {
                (best, bestOrder) = (card, order);
            }
        }

        return Results.Success(best?.Id);
    }

    private static bool IsLinear(BoardCardRow card, IReadOnlyList<BoardCardHistoryRow> lines) => card.Source?.Kind == BoardCardSource.Linear || Recorded(lines);

    private static bool Recorded(IReadOnlyList<BoardCardHistoryRow> lines) =>
        lines.Any(static l => l.IsHold() && l.Target?.StartsWith(BoardCardTarget.SourceWord + ":", StringComparison.Ordinal) == true);
}
