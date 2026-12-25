using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Features.Boards;

/// <summary>Puts on each card of a board the subtasks of its issue, or the issue it is a subtask of. Read at the time of the board read and never stored: no card moves.</summary>
/// <param name="views">The cards and boards, to say which other board holds a subtask.</param>
/// <param name="issues">The stored Linear issues.</param>
internal sealed class CardSubtasks(IViewReader views, ILinearIssueFacts issues)
{
    /// <summary>The board with its cards' subtasks. The count is an extra: when Linear's store can't be read, the board comes as it was.</summary>
    /// <param name="board">The composed board.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The board.</returns>
    public async ValueTask<ComposedBoard> Join(ComposedBoard board, CancellationToken cancellationToken)
    {
        string[] keys = [.. board.Cards.Select(static c => c.Card.IssueKey).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];
        if (keys.Length == 0)
        {
            return board;
        }

        var read = await issues.Subtasks(keys, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value.Count == 0)
        {
            return board;
        }

        var family = new Family(
            read.Value.ToLookup(static s => s.Parent, StringComparer.OrdinalIgnoreCase),
            read.Value.ToLookup(static s => s.IssueKey, static s => s.Parent, StringComparer.OrdinalIgnoreCase),
            await Elsewhere(board.Board.Id, cancellationToken).ConfigureAwait(false),
            await SyncedAt(cancellationToken).ConfigureAwait(false));
        return board with { Cards = [.. board.Cards.Select(c => With(c, family))] };
    }

    private static BoardCardView With(BoardCardView card, Family family)
    {
        if (card.Card.IssueKey is not { } key)
        {
            return card;
        }

        BoardSubtask[] children = [.. family.Children[key].Select(s => new BoardSubtask(s.IssueKey, s.Title, s.StateType, s.State, family.Elsewhere.GetValueOrDefault(s.IssueKey)))];
        return card with
        {
            PartOf = family.Parents[key].FirstOrDefault(),
            Subtasks = children.Length == 0 ? null : BoardSubtasks.Of(children, family.SyncedAt),
        };
    }

    private async ValueTask<DateTimeOffset?> SyncedAt(CancellationToken cancellationToken)
    {
        var source = await issues.Source(cancellationToken).ConfigureAwait(false);
        return source.IsError ? null : source.Value.Feed.LastSyncedAt;
    }

    // why: the name of another board is shown only for an issue that has no card here; a board that can't be read leaves the names out
    private async ValueTask<Dictionary<string, string>> Elsewhere(BoardId here, CancellationToken cancellationToken)
    {
        var cards = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        var boards = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        return cards.IsError || boards.IsError ? new(StringComparer.OrdinalIgnoreCase) : Names(here, cards.Value, boards.Value);
    }

    private static Dictionary<string, string> Names(BoardId here, IReadOnlyList<BoardCardRow> cards, IReadOnlyList<BoardRow> boards)
    {
        var open = boards.Where(static b => !b.Archived).ToDictionary(static b => b.Id, static b => b.Name);
        var mine = cards.Where(c => c.Board == here && !c.Removed).Select(static c => c.IssueKey).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var card in cards.Where(static c => !c.Removed).OrderBy(static c => c.Archived).ThenBy(static c => c.Id.Value, StringComparer.Ordinal))
        {
            if (card.IssueKey is { } key && !mine.Contains(key) && open.TryGetValue(card.Board, out var name))
            {
                _ = found.TryAdd(key, name);
            }
        }

        return found;
    }

    private sealed record Family(ILookup<string, LinearSubtaskFacts> Children, ILookup<string, string> Parents, Dictionary<string, string> Elsewhere, DateTimeOffset? SyncedAt);
}
