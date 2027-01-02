using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Settles a card whose PR merged (boards spec REQ-9, REQ-10), under the card's lock (<see cref="ICardAutomationGate"/>), so hands-off lands before all of it or after it. In order: the run may do it
/// (<see cref="BoardSettleAuthority"/>), a stored PR record or the run's merge event says merged, the host still holds the lease, the card's worktrees are removed (never forced; one that has to stay is named, linked to the card with the reason, and doesn't hold the card back), the card moves to its board's last column. Every check comes before the first change.
/// A crash between the removal and the move leaves a card with no worktree: the retry finds none to remove and moves it. An error after the removal carries the removed names (<see cref="SettledWorktrees.On"/>). The card writer takes no card lock, so calling it in here can't deadlock.
/// </summary>
/// <param name="gate">The card's lock and the hands-off check.</param>
/// <param name="authority">Whether the run may settle the card.</param>
/// <param name="pulls">The stored PR records.</param>
/// <param name="lookup">The card and board view reads.</param>
/// <param name="trees">The card's worktrees.</param>
/// <param name="cards">The card writer.</param>
/// <param name="held">The lease this host holds; checked before any disk or registry mutation.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class BoardSettler(ICardAutomationGate gate, BoardSettleAuthority authority, IOpenPrIndex pulls, BoardSettleLookup lookup, BoardSettleWorktrees trees, IBoardCards cards, HeldLease held) : IBoardSettlePort
{
    private const int MaxReason = 250;   // a link's note is at most 300 characters

    public ValueTask<Result<BoardSettled>> Settle(WorkflowRunId run, BoardCardId card, CancellationToken cancellationToken) =>
        gate.Automated(card, (row, ct) => Held(run, row, ct), cancellationToken);

    public async ValueTask<Result<BoardSettled?>> SettleByPr(WorkflowRunId run, string pr, CancellationToken cancellationToken)
    {
        if (!BoardPr.TryParse(pr?.Trim(), out var repo, out var number))
        {
            return SindriErrors.GraphBlockFailed.With("board_settle needs a valid cardId or PR (owner/repo#N)");
        }

        var match = await lookup.FindByPr(BoardPr.Format(repo, number), cancellationToken).ConfigureAwait(false);
        if (match.IsError)
        {
            return match.Error;
        }

        if (match.Value is not { } card)
        {
            return Results.Success<BoardSettled?>(value: null);
        }

        var settled = await Settle(run, card.Id, cancellationToken).ConfigureAwait(false);
        return settled.IsError ? settled.Error : Results.Success<BoardSettled?>(settled.Value);
    }

    private async ValueTask<Result<BoardSettled>> Held(WorkflowRunId run, BoardCardRow card, CancellationToken cancellationToken)
    {
        var trigger = await authority.Allowed(run, card, cancellationToken).ConfigureAwait(false);
        if (trigger.IsError)
        {
            return trigger.Error;
        }

        var pr = await Merged(card, trigger.Value, cancellationToken).ConfigureAwait(false);
        if (pr.IsError)
        {
            return pr.Error;
        }

        if (!BoardSettleTrigger.StartedByOwner(trigger.Value))
        {
            var autoMoveOff = await lookup.AutoMoveIsOff(card, cancellationToken).ConfigureAwait(false);
            if (autoMoveOff.IsError)
            {
                return autoMoveOff.Error;
            }

            if (autoMoveOff.Value)
            {
                return new BoardSettled(card.Id, card.Column, [], Changed: false) { Note = "Auto-move is off" };
            }
        }

        return await SettleCard(run, card, pr.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<BoardSettled>> SettleCard(WorkflowRunId run, BoardCardRow card, (string Pr, string? HeadSha) pr, CancellationToken cancellationToken)
    {
        var column = await lookup.LastColumn(card, cancellationToken).ConfigureAwait(false);
        if (column.IsError)
        {
            return column.Error;
        }

        if (held.Current is null)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var cleaned = await trees.Remove(run, card, pr.Pr, pr.HeadSha, cancellationToken).ConfigureAwait(false);
        if (cleaned.IsError)
        {
            return cleaned.Error;
        }

        var settled = await Finish(card, column.Value, cleaned.Value, cancellationToken).ConfigureAwait(false);
        return settled.IsError ? cleaned.Value.On(settled.Error) : settled;
    }

    // the kept trees go on the card, then the card moves
    private async ValueTask<Result<BoardSettled>> Finish(BoardCardRow card, string column, SettledWorktrees worktrees, CancellationToken cancellationToken)
    {
        foreach (var kept in worktrees.Kept)
        {
            // why a link: it stays in the archived card's history, a second settle writes no second one, and it leaves the card's version alone
            var reason = "worktree kept: " + SafeText.Line(SafeText.Escape(kept.Reason), MaxReason);
            var linked = await cards.Link(new BoardCardLinking(card.Id, BoardCardLinkKind.Evidence, kept.Path, From: reason), cancellationToken).ConfigureAwait(false);
            if (linked.IsError && !Unlinkable(linked.Error))
            {
                return linked.Error;
            }
        }

        var moved = await cards.Move(new BoardCardMoving(card.Id, column, card.Version, Automated: true) { Archive = true }, cancellationToken).ConfigureAwait(false);
        return moved.IsError ? moved.Error : new BoardSettled(card.Id, moved.Value.Card.Column, worktrees.Removed, moved.Value.Changed) { Kept = [.. worktrees.Kept.Select(static k => k.Reason)] };
    }

    // why: another card holds the link, or the path is too long for one; no retry changes that, and the step's output still names the tree
    private static bool Unlinkable(Error error) =>
        string.Equals(error.Code, SindriErrors.CardLinkConflict.Code, StringComparison.Ordinal) || string.Equals(error.Code, SindriErrors.InvalidInput.Code, StringComparison.Ordinal);

    // the card's PR and its merged head commit, once a stored record or the run's own merge event says it merged
    private async ValueTask<Result<(string Pr, string? HeadSha)>> Merged(BoardCardRow card, string trigger, CancellationToken cancellationToken)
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

        if (closed.Value?.TryGetValue(pr, out var found) == true)
        {
            return found.Merged ? (pr, found.HeadSha) : NotMerged(pr);
        }

        // why: the event starts the run at once, the stored record learns of the merge at the next GitHub sync (issue 5849)
        if (BoardSettleTrigger.SaysMerged(trigger, card, out var head))
        {
            return (pr, head);
        }

        return closed.Value is null
            ? SindriErrors.GraphBlockFailed.With($"board_settle: the stored GitHub records can't say whether {pr} merged (sindri doctor shows the source)")
            : NotMerged(pr);
    }

    private static Error NotMerged(string pr) => SindriErrors.GraphBlockFailed.With($"board_settle: no stored record says {pr} merged; a record is stored at the next GitHub sync");
}
