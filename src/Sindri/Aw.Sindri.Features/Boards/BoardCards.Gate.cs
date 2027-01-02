using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The hands-off, move and remove/restore writes of <see cref="BoardCards"/> (boards spec REQ-9). Each is keyed by the version it moves the card to, a key every version-bumping card write
/// shares, so a move and a hands-off flag that read the same version can't both be recorded: the loser reads again and decides on the new card. The caller holds the card's lock
/// (<see cref="ICardAutomationGate"/>); the key is what still holds when it doesn't.
/// </summary>
internal sealed partial class BoardCards
{
    public async ValueTask<Result<BoardCardWritten>> SetHandsOff(BoardCardFlagging flag, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(flag);
        if (held.Current is not { } grant)
        {
            return NotRunning();
        }

        for (var attempt = 0; attempt < Tries; attempt++)
        {
            var written = await FlagOnce(flag, grant, cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return written.Error;
            }

            if (written.Value is { } done)
            {
                return done;
            }
        }

        return Raced(flag.Card);
    }

    public async ValueTask<Result<BoardCardWritten>> Move(BoardCardMoving move, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(move);
        if (held.Current is not { } grant)
        {
            return NotRunning();
        }

        for (var attempt = 0; attempt < Tries; attempt++)
        {
            var written = await MoveOnce(move, grant, cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return written.Error;
            }

            if (written.Value is { } done)
            {
                return done;
            }
        }

        return Raced(move.Card);
    }

    public async ValueTask<Result<BoardCardWritten>> SetRemoved(BoardCardArchiving archiving, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(archiving);
        if (held.Current is not { } grant)
        {
            return NotRunning();
        }

        for (var attempt = 0; attempt < Tries; attempt++)
        {
            var written = await RemoveOnce(archiving, grant, cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return written.Error;
            }

            if (written.Value is { } done)
            {
                return done;
            }
        }

        return Raced(archiving.Card);
    }

    // one read and one decision: the card, or null when the removal or restore lost its version to another writer
    private async ValueTask<Result<BoardCardWritten?>> RemoveOnce(BoardCardArchiving archiving, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var read = await Current(archiving.Card, archiving.Version, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var card = read.Value;
        if (IsWhereAsked(card, archiving.Archived))
        {
            return new BoardCardWritten(card, Sequence: null, Changed: false);
        }

        // why: a card cleanup already took off stays automatic, so a reopen can still bring it back
        if (archiving.Archived && card.Archived)
        {
            return SindriErrors.InvalidInput.With($"The card {card.Id.Value} is already off its board (automatic cleanup archived it)");
        }

        var set = new BoardCardArchiveSet(card.Id, archiving.Archived, card.Version + 1) { Hold = archiving.Archived ? null : archiving.Hold };
        var entry = events.Entry(EventTypes.BoardCardArchiveSet, set, Versioned(card.Id, set.Version));
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error
            : appended.Value.AlreadyRecorded ? Results.Success<BoardCardWritten?>(value: null)
            : new BoardCardWritten(
                card with { Archived = set.Archived, Removed = set.Archived, HandsOff = card.HandsOff || set.Hold is not null, Version = set.Version, UpdatedAt = entry.Envelope.OccurredAt, AutoMove = null },
                appended.Value.Sequence, Changed: true);
    }

    // off the board means removed by a person; back on it means neither removed nor archived by cleanup
    private static bool IsWhereAsked(BoardCardRow card, bool off) => off ? card.Removed : !card.Archived;

    // one read and one decision: the card, or null when the flag lost its version to another writer
    private async ValueTask<Result<BoardCardWritten?>> FlagOnce(BoardCardFlagging flag, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var read = await Current(flag.Card, flag.Version, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var card = read.Value;
        if (card.HandsOff == flag.HandsOff)
        {
            return new BoardCardWritten(card, Sequence: null, Changed: false);
        }

        var set = new BoardCardFlagsSet(card.Id, flag.HandsOff, card.Version + 1) { Reason = flag.Reason };
        var entry = events.Entry(EventTypes.BoardCardFlagsSet, set, Versioned(card.Id, set.Version));
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error
            : appended.Value.AlreadyRecorded ? Results.Success<BoardCardWritten?>(value: null)
            : new BoardCardWritten(card with { HandsOff = flag.HandsOff, Version = set.Version, UpdatedAt = entry.Envelope.OccurredAt }, appended.Value.Sequence, Changed: true);
    }

    // one read and one decision: the card, or null when the move lost its version to another writer (a hands-off flag among them: the next read refuses an automated move)
    private async ValueTask<Result<BoardCardWritten?>> MoveOnce(BoardCardMoving move, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var read = await Current(move.Card, move.Version, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var card = read.Value;
        if (card.Removed)
        {
            return OffBoard(card.Id);
        }

        if (move.Automated && card.HandsOff)
        {
            return CardAutomationGate.HandsOff(card.Id);
        }

        var board = await views.Get<BoardRow>(ViewNames.Boards, card.Board.Value, cancellationToken).ConfigureAwait(false);
        return board.IsError ? board.Error : await AppendMove(card, board.Value?.Columns ?? [], move, grant, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<BoardCardWritten?>> AppendMove(BoardCardRow card, IReadOnlyList<string> columns, BoardCardMoving move, LeaseGrant grant, CancellationToken cancellationToken)
    {
        if (BoardCardRules.Column(columns, move.Column) is not { } column)
        {
            return SindriErrors.InvalidInput.With($"the board {card.Board.Value} has no column '{SafeText.Line(SafeText.Escape(move.Column), 80)}' (its columns: {string.Join(", ", columns)})");
        }

        if (string.Equals(card.Column, column, StringComparison.Ordinal) && card.Archived == move.Archive)
        {
            return new BoardCardWritten(card, Sequence: null, Changed: false);
        }

        var moved = new BoardCardMoved(card.Id, column, card.Version + 1) { Archived = move.Archive, Run = move.Run };
        var entry = events.Entry(EventTypes.BoardCardMoved, moved, Versioned(card.Id, moved.Version));
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error
            : appended.Value.AlreadyRecorded ? Results.Success<BoardCardWritten?>(value: null)
            : new BoardCardWritten(card with
            {
                Column = column,
                ProofSummary = card.ProofSummary?.Moved(card.Column, column, BoardRow.DoneColumn(columns), card.PrimaryPr is not null),
                Version = moved.Version,
                UpdatedAt = entry.Envelope.OccurredAt,
                Archived = move.Archive,
            },
                appended.Value.Sequence, Changed: true);
    }
}
