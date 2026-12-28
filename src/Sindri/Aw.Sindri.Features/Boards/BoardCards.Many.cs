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
/// title, and a call writes notes only to a card that has none, once, so a second delivery changes nothing a person has changed since.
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

        return await AddAll(board, request, key, grant, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<(long Sequence, IReadOnlyList<AddedBoardCard> Cards)>> AddAll(
        BoardId board, AddBoardCardsRequest request, string key, LeaseGrant grant, CancellationToken cancellationToken)
    {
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
            var written = await AddOne(new BoardCardUpsert(board, source, title, Column: request.Column), cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return Partly(written.Error, added.Count, request.Cards.Count);
            }

            var (row, at, isNew) = written.Value;
            added.Add(new AddedBoardCard(row.Id, isNew));
            var noted = await FirstNotes(row, isNew, card.Notes, grant, cancellationToken).ConfigureAwait(false);
            if (noted.IsError)
            {
                return Partly(noted.Error, added.Count, request.Cards.Count);
            }

            sequence = Math.Max(sequence, Math.Max(at, noted.Value));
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
            : error with { Message = string.Create(CultureInfo.InvariantCulture, $"{error.Message}. {done} of {all} cards are on the board; send the same call with the same key to finish") };

    // why: a card that exists is not upserted: that would take back a title a person has changed since
    private async ValueTask<Result<(BoardCardRow Row, long Sequence, bool Added)>> AddOne(BoardCardUpsert upsert, CancellationToken cancellationToken)
    {
        var id = BoardCardIds.For(upsert.Board, upsert.Source);
        var found = await Fresh<BoardCardRow>(ViewNames.BoardCards, id.Value, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is { } there)
        {
            return (there, 0L, false);
        }

        var written = await Upsert(upsert, cancellationToken).ConfigureAwait(false);
        return written.IsError ? written.Error : (written.Value.Card, written.Value.Sequence ?? 0, written.Value.Changed);
    }

    // why: a card that was there keeps the notes it has. The key is the card alone, so what a call wrote once is never written again, also after a person cleared it
    private async ValueTask<Result<long>> FirstNotes(BoardCardRow card, bool isNew, string? notes, LeaseGrant grant, CancellationToken cancellationToken)
    {
        if (card.Archived || string.IsNullOrWhiteSpace(notes) || (!isNew && card.Notes is not null))
        {
            return 0L;
        }

        var set = new BoardCardDetailsSet(card.Id, scrubber.Scrub(notes.Trim()), Priority: null, Due: null, Labels: null);
        var entry = events.Entry(EventTypes.BoardCardDetailsSet, set, $"{EventTypes.BoardCardDetailsSet}:{card.Id.Value}:added");
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : appended.Value.AlreadyRecorded ? 0L : appended.Value.Sequence;
    }
}
