using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>The reopen writes of <see cref="BoardCards"/>.</summary>
internal sealed partial class BoardCards
{
    public async ValueTask<Result<BoardCardWritten>> Reopen(BoardCardReopening reopen, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reopen);
        if (held.Current is not { } grant)
        {
            return NotRunning();
        }

        if (Text(reopen.Reason, BoardCardRules.MaxNote) is not { } reason)
        {
            return SindriErrors.InvalidInput.With($"a reopen reason is 1 to {BoardCardRules.MaxNote} characters on one line");
        }

        var named = RevertPr(reopen.RevertPr);
        if (named.IsError)
        {
            return named.Error;
        }

        var revert = named.Value;
        var wanted = reopen with { Reason = reason, RevertPr = revert };
        for (var attempt = 0; attempt < Tries; attempt++)
        {
            var written = await ReopenOnce(wanted, grant, cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return written.Error;
            }

            if (written.Value is { } done)
            {
                return revert is null || !done.Changed ? done : await LinkRevert(done, revert, cancellationToken).ConfigureAwait(false);
            }
        }

        return Raced(reopen.Card);
    }

    public async ValueTask<Result<IReadOnlyList<BoardCardWritten>>> ReopenReverted(string revertedPr, string revertPr, CancellationToken cancellationToken)
    {
        if (!BoardPr.TryParse(revertedPr?.Trim(), out var repo, out var number) || !BoardPr.TryParse(revertPr?.Trim(), out var byRepo, out var byNumber))
        {
            return SindriErrors.InvalidInput.With("a PR is named owner/name#42");
        }

        var target = BoardCardTarget.OfPr(BoardPr.Format(repo, number));
        var lines = await Holding(target, cancellationToken).ConfigureAwait(false);
        if (lines.IsError)
        {
            return lines.Error;
        }

        var by = BoardPr.Format(byRepo, byNumber);
        var reopened = new List<BoardCardWritten>();
        foreach (var card in lines.Value.Where(static l => l.IsHold()).Select(static l => l.Card).Distinct())
        {
            // why: reverting a revert that once reopened the card puts the fix back, so it reopens nothing
            if (ReopenedBy(lines.Value, card))
            {
                continue;
            }

            var written = await ReopenRevertedCard(card, by, cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return written.Error;
            }

            if (written.Value is { } done)
            {
                reopened.Add(done);
            }
        }

        return reopened;
    }

    // why: this reopen is automation and it moves the column, so it runs under the card's lock (ICardAutomationGate.Automated):
    // a hands-off card is left alone (NoAutoMoveWhenHandsOff) even when hands-off races this reopen, and the sweep asks again on every tick
    private async ValueTask<Result<BoardCardWritten?>> ReopenRevertedCard(BoardCardId card, string by, CancellationToken cancellationToken)
    {
        var written = await gate.Automated(
            card,
            (row, ct) => Reopen(new BoardCardReopening(card, $"Reverted by {by}", by, row.Version), ct),
            cancellationToken).ConfigureAwait(false);
        return written.IsError && SkipOnRevertReopen(written.Error.Code) ? Results.Success<BoardCardWritten?>(value: null)
            : written.IsError ? written.Error
            : written.Value;
    }

    private static bool SkipOnRevertReopen(string code) =>
        string.Equals(code, SindriErrors.CardHandsOff.Code, StringComparison.Ordinal)
        || string.Equals(code, SindriErrors.CardNotFound.Code, StringComparison.Ordinal)
        || string.Equals(code, SindriErrors.CardConflict.Code, StringComparison.Ordinal);

    // the revert PR as a board names it; null when none was sent
    private static Result<string?> RevertPr(string? typed)
    {
        if (typed is null)
        {
            return Results.Success<string?>(value: null);
        }

        return BoardPr.TryParse(typed.Trim(), out var repo, out var number) ? Results.Success<string?>(BoardPr.Format(repo, number)) : SindriErrors.InvalidInput.With("a PR is named owner/name#42");
    }

    // the history lines that name the target, once the views hold every recorded event
    private async ValueTask<Result<IReadOnlyList<BoardCardHistoryRow>>> Holding(string target, CancellationToken cancellationToken)
    {
        var head = await ledger.Head(cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        var reached = await progress.WaitFor(head.Value, Wait, cancellationToken).ConfigureAwait(false);
        return reached.IsError ? reached.Error : await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Target, target, cancellationToken).ConfigureAwait(false);
    }

    // one read and one decision: the card, or null when the reopen lost its version to another writer
    private async ValueTask<Result<BoardCardWritten?>> ReopenOnce(BoardCardReopening reopen, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var read = await Current(reopen.Card, reopen.Version, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var card = read.Value;
        // why: a revert PR reopens its card once, whatever reopened the card after it; the history says so, the card's last reopen may name another PR or none
        if (reopen.RevertPr is { } revert)
        {
            var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Target, BoardCardTarget.OfPr(revert), cancellationToken).ConfigureAwait(false);
            if (lines.IsError)
            {
                return lines.Error;
            }

            if (ReopenedBy(lines.Value, card.Id))
            {
                return new BoardCardWritten(card, Sequence: null, Changed: false);
            }
        }

        var board = await views.Get<BoardRow>(ViewNames.Boards, card.Board.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        var reopened = new BoardCardReopened(card.Id, BoardCardRules.ReopenColumn(board.Value?.Columns ?? [], card.Column), reopen.Reason, reopen.RevertPr, card.Version + 1);
        var entry = events.Entry(EventTypes.BoardCardReopened, reopened, ReopenKey(reopened));
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        var at = entry.Envelope.OccurredAt;
        return appended.IsError ? appended.Error
            : appended.Value.AlreadyRecorded ? Results.Success<BoardCardWritten?>(value: null)
            : new BoardCardWritten(card with { Column = reopened.Column, Version = reopened.Version, UpdatedAt = at, Reopened = new BoardCardReopen(reopen.Reason, reopen.RevertPr, at) }, appended.Value.Sequence, Changed: true);
    }

    // whether a line of the revert PR these lines name says it reopened the card
    private static bool ReopenedBy(IReadOnlyList<BoardCardHistoryRow> lines, BoardCardId card) => lines.Any(l => l.Card == card && l.Change == BoardCardChange.Reopened);

    // a revert is keyed by the card and the revert PR, so the ledger refuses a second one too; a reopen by hand shares the version key
    private static string ReopenKey(BoardCardReopened reopened) => reopened.RevertPr is { } revert
        ? $"{EventTypes.BoardCardReopened}:{reopened.Card.Value}:{Hash(BoardCardTarget.OfPr(revert))}"
        : Versioned(reopened.Card, reopened.Version);

    // the revert PR joins the card's history; a revert PR another card holds shows as that card's conflict and the reopen stands
    private async ValueTask<Result<BoardCardWritten>> LinkRevert(BoardCardWritten reopened, string revert, CancellationToken cancellationToken)
    {
        var linked = await Link(new BoardCardLinking(reopened.Card.Id, BoardCardLinkKind.Pr, revert, Primary: false, "revert"), cancellationToken).ConfigureAwait(false);
        return linked.IsError && !string.Equals(linked.Error.Code, SindriErrors.CardLinkConflict.Code, StringComparison.Ordinal)
            ? linked.Error
            : reopened with { Sequence = linked.IsError ? reopened.Sequence : linked.Value.Sequence ?? reopened.Sequence };
    }
}
