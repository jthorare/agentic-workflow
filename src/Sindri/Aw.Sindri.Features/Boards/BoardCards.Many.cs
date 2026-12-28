using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Several new cards in one call (issue 6102). Everything a card can be refused for is checked before the first write. A card's source is made of the call's key and its
/// title, and a call writes a card's notes once, so a second delivery changes nothing a person has changed since.
/// </summary>
internal sealed partial class BoardCards : IBoardCardBatches
{
    private const int MaxBatch = 50;
    private const int MaxBatchKey = 100;

    public async ValueTask<Result<(long Sequence, IReadOnlyList<AddedBoardCard> Cards)>> AddMany(BoardId board, AddBoardCardsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (held.Current is not { } grant)
        {
            return NotRunning();
        }

        if (BoardCardRules.Line(request.Key, MaxBatchKey) is not { } key)
        {
            return SindriErrors.InvalidInput.With($"a key is 1 to {MaxBatchKey} characters on one line");
        }

        if (Refused(request.Cards) is { } refused)
        {
            return refused;
        }

        var added = new List<AddedBoardCard>(request.Cards.Count);
        var sequence = 0L;
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var card in request.Cards)
        {
            // why: two cards of one list may have the same title, so each is also told apart by how many came before it
            var title = card.Title.Trim();
            var before = seen.GetValueOrDefault(title);
            seen[title] = before + 1;
            var source = BoardCardIds.Local(string.Create(CultureInfo.InvariantCulture, $"add-many:{key}\n{before}\n{title}"));
            var written = await AddOne(new BoardCardUpsert(board, source, title, Column: request.Column), card.Notes, grant, cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return Partly(written.Error, added.Count, request.Cards.Count);
            }

            sequence = Math.Max(sequence, written.Value.Sequence);
            added.Add(written.Value.Card);
        }

        return (sequence, added);
    }

    private Error? Refused(IReadOnlyList<NewBoardCard>? cards)
    {
        if (cards is not { Count: > 0 and <= MaxBatch })
        {
            return SindriErrors.InvalidInput.With($"a call adds 1 to {MaxBatch} cards");
        }

        for (var place = 1; place <= cards.Count; place++)
        {
            if (Why(cards[place - 1]) is { } why)
            {
                return SindriErrors.InvalidInput.With(string.Create(CultureInfo.InvariantCulture, $"card {place}: {why}; no card was added"));
            }
        }

        return null;
    }

    private string? Why(NewBoardCard? card) =>
        Text(card?.Title, BoardCardRules.MaxTitle) is null ? $"a card title is 1 to {BoardCardRules.MaxTitle} characters on one line"
        : card?.Notes?.Length > MaxNotes ? $"notes are at most {MaxNotes} characters"
        : null;

    private static Error Partly(Error error, int done, int all) =>
        done == 0
            ? error
            : error with { Message = string.Create(CultureInfo.InvariantCulture, $"{error.Message}. {done} of {all} cards are on the board; send the same call with the same key to add the rest") };

    // why: a card that exists is not upserted: that would take back a title a person has changed since
    private async ValueTask<Result<(long Sequence, AddedBoardCard Card)>> AddOne(BoardCardUpsert upsert, string? notes, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var id = BoardCardIds.For(upsert.Board, upsert.Source);
        var found = await Fresh<BoardCardRow>(ViewNames.BoardCards, id.Value, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var (row, sequence, added) = (found.Value, 0L, false);
        if (row is null)
        {
            var written = await Upsert(upsert, cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return written.Error;
            }

            (row, sequence, added) = (written.Value.Card, written.Value.Sequence ?? 0, written.Value.Changed);
        }

        if (row.Archived || string.IsNullOrWhiteSpace(notes))
        {
            return (sequence, new AddedBoardCard(id, added));
        }

        var noted = await FirstNotes(id, notes, grant, cancellationToken).ConfigureAwait(false);
        return noted.IsError ? noted.Error : (Math.Max(sequence, noted.Value), new AddedBoardCard(id, added));
    }

    // keyed by the card alone: the notes a card was added with are recorded once, whatever was written to it later
    private async ValueTask<Result<long>> FirstNotes(BoardCardId card, string notes, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var set = new BoardCardDetailsSet(card, scrubber.Scrub(notes.Trim()), Priority: null, Due: null, Labels: null);
        var entry = events.Entry(EventTypes.BoardCardDetailsSet, set, $"{EventTypes.BoardCardDetailsSet}:{card.Value}:added");
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : appended.Value.AlreadyRecorded ? 0L : appended.Value.Sequence;
    }
}
