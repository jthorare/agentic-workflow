using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Puts the issue typed into a board's add box on the board (issue 5952): adds its card, or brings back the one a person removed or cleanup archived, in the column it was typed
/// in. A card that is on the board stays as it is. The issue is looked up first; the writes then run with the card's lock held, and each reads the card again, so the
/// closed-issue cleanup can't come between an add and its hold. Nothing here starts a run.
/// </summary>
/// <param name="pasted">Reads the issue.</param>
/// <param name="cards">The card writer.</param>
/// <param name="gate">The card's lock.</param>
internal sealed class PastedIssueCard(PastedIssue pasted, IBoardCards cards, ICardAutomationGate gate)
{
    /// <summary>Puts the issue on the board.</summary>
    /// <param name="board">The board.</param>
    /// <param name="title">What was typed.</param>
    /// <param name="column">The column it was typed in; null is the board's first for a new card and the card's own for one that comes back.</param>
    /// <param name="cancellationToken">Cancels the reads and the writes.</param>
    /// <returns>The card, null when the title names no issue, or the error of a read or a write.</returns>
    internal async ValueTask<Result<BoardCardWritten?>> Put(BoardId board, string title, string? column, CancellationToken cancellationToken)
    {
        var read = await pasted.Read(board, title, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        if (read.Value is not { } named)
        {
            return Results.Success<BoardCardWritten?>(value: null);
        }

        // why: an add takes the lock of the issue key's card, which a project sync takes too, so the two make one card
        var locked = named.Add is { IssueKey: { } key } ? BoardCardIds.For(board, BoardCardIds.OfIssueKey(key)) : named.Card;
        return await gate.Owner(locked, ct => Write(named, column, ct), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<BoardCardWritten?>> Write(PastedIssue.Named named, string? column, CancellationToken cancellationToken)
    {
        if (named.Add is { } add)
        {
            var added = await cards.Upsert(add with { Column = column }, cancellationToken).ConfigureAwait(false);
            if (added.IsError)
            {
                return added.Error;
            }

            if (added.Value.Card is { Removed: false, Archived: false })
            {
                return await Hold(added.Value, named.Hold, cancellationToken).ConfigureAwait(false);
            }

            named = named with { Card = added.Value.Card.Id };
        }

        return await BringBack(named, column, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<BoardCardWritten?>> Hold(BoardCardWritten added, string? hold, CancellationToken cancellationToken)
    {
        if (hold is null || !added.Changed)
        {
            return added;
        }

        var held = await cards.SetHandsOff(new BoardCardFlagging(added.Card.Id, HandsOff: true) { Reason = hold }, cancellationToken).ConfigureAwait(false);
        return held.IsError ? held.Error : held.Value;
    }

    private async ValueTask<Result<BoardCardWritten?>> BringBack(PastedIssue.Named named, string? column, CancellationToken cancellationToken)
    {
        var restored = await cards.SetRemoved(new BoardCardArchiving(named.Card, Archived: false, Version: null, named.Hold), cancellationToken).ConfigureAwait(false);
        if (restored.IsError)
        {
            return restored.Error;
        }

        if (!restored.Value.Changed || column is null)
        {
            return restored.Value;
        }

        var moved = await cards.Move(new BoardCardMoving(named.Card, column), cancellationToken).ConfigureAwait(false);
        return moved.IsError ? moved.Error : moved.Value.Changed ? moved.Value : restored.Value;
    }
}
