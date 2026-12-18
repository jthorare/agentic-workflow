using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Settles a card whose PR merged (boards spec REQ-9, REQ-10), under the card's lock (<see cref="ICardAutomationGate"/>), so hands-off lands before all of it or after it. In order: the run may do it
/// (<see cref="BoardSettleAuthority"/>), a stored PR record says merged, the host still holds the lease, the card's worktrees are removed (never forced), the card moves to its board's last column. Every check comes before the first change.
/// A crash between the removal and the move leaves a card with no worktree: the retry finds none to remove and moves it. The card writer takes no card lock, so calling it in here can't deadlock.
/// </summary>
/// <param name="gate">The card's lock and the hands-off check.</param>
/// <param name="authority">Whether the run may settle the card.</param>
/// <param name="pulls">The stored PR records.</param>
/// <param name="views">The card's board.</param>
/// <param name="trees">The card's worktrees.</param>
/// <param name="cards">The card writer.</param>
/// <param name="held">The lease this host holds; checked before any disk or registry mutation.</param>
internal sealed class BoardSettler(ICardAutomationGate gate, BoardSettleAuthority authority, IOpenPrIndex pulls, IViewReader views, BoardSettleWorktrees trees, IBoardCards cards, HeldLease held) : IBoardSettlePort
{
    public ValueTask<Result<BoardSettled>> Settle(WorkflowRunId run, BoardCardId card, CancellationToken cancellationToken) =>
        gate.Automated(card, (row, ct) => Held(run, row, ct), cancellationToken);

    private async ValueTask<Result<BoardSettled>> Held(WorkflowRunId run, BoardCardRow card, CancellationToken cancellationToken)
    {
        if (await authority.Refusal(run, card, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var pr = await Merged(card, cancellationToken).ConfigureAwait(false);
        if (pr.IsError)
        {
            return pr.Error;
        }

        var column = await LastColumn(card, cancellationToken).ConfigureAwait(false);
        if (column.IsError)
        {
            return column.Error;
        }

        if (held.Current is null)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var removed = await trees.Remove(card, pr.Value.Pr, pr.Value.HeadSha, cancellationToken).ConfigureAwait(false);
        if (removed.IsError)
        {
            return removed.Error;
        }

        var moved = await cards.Move(new BoardCardMoving(card.Id, column.Value, card.Version, Automated: true), cancellationToken).ConfigureAwait(false);
        return moved.IsError ? moved.Error : new BoardSettled(card.Id, moved.Value.Card.Column, removed.Value, moved.Value.Changed);
    }

    // the card's PR and its merged head commit, once a stored record says it merged
    private async ValueTask<Result<(string Pr, string? HeadSha)>> Merged(BoardCardRow card, CancellationToken cancellationToken)
    {
        if (!BoardPr.TryParse(card.PrimaryPr, out var repo, out var number))
        {
            return SindriErrors.GraphBlockFailed.With($"board_settle: the card {card.Id.Value} has no pull request, so nothing merged");
        }

        var pr = BoardPr.Format(repo, number);
        var closed = await pulls.Closed([pr], cancellationToken).ConfigureAwait(false);
        if (closed.IsError)
        {
            return closed.Error;
        }

        if (closed.Value is not { } records)
        {
            return SindriErrors.GraphBlockFailed.With($"board_settle: the stored GitHub records can't say whether {pr} merged (sindri doctor shows the source)");
        }

        return records.TryGetValue(pr, out var found) && found.Merged
            ? (pr, found.HeadSha)
            : SindriErrors.GraphBlockFailed.With($"board_settle: no stored record says {pr} merged; a record is stored at the next GitHub sync");
    }

    // why: the last column is where finished work ends up, as BoardCardRules.ReopenColumn reads it; boards can name it anything
    private async ValueTask<Result<string>> LastColumn(BoardCardRow card, CancellationToken cancellationToken)
    {
        var board = await views.Get<BoardRow>(ViewNames.Boards, card.Board.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        return board.Value is { Columns: [.., var last] }
            ? last
            : SindriErrors.GraphBlockFailed.With($"board_settle: the board {card.Board.Value} has no columns");
    }
}
