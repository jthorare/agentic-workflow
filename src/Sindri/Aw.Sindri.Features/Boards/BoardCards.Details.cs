using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Features.Boards;

/// <summary>The write of a card's own fields (issue 5808). It keeps the card's version, so it races no move and leaves automation alone; the last write wins.</summary>
internal sealed partial class BoardCards : IBoardCardDetails
{
    private const int MaxNotes = 8_000;
    private const int MaxField = 300;

    public async ValueTask<Result<BoardCardWritten>> SetDetails(BoardCardDetailing details, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(details);
        if (held.Current is not { } grant)
        {
            return NotRunning();
        }

        if (details.Notes?.Length > MaxNotes || new[] { details.Priority, details.Due, details.Labels }.Any(static f => f?.Length > MaxField))
        {
            return SindriErrors.InvalidInput.With($"notes are at most {MaxNotes} characters; priority, due and labels at most {MaxField}");
        }

        var read = await Current(details.Card, seen: null, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var card = read.Value;
        var set = new BoardCardDetailsSet(card.Id, Changed(details.Notes, card.Notes), Changed(details.Priority, card.Priority), Changed(details.Due, card.Due), Changed(details.Labels, card.Labels), Changed(details.Agent, card.Agent));
        if (set is { Notes: null, Priority: null, Due: null, Labels: null, Agent: null })
        {
            return new BoardCardWritten(card, Sequence: null, Changed: false);
        }

        var entry = events.Entry(EventTypes.BoardCardDetailsSet, set, $"{EventTypes.BoardCardDetailsSet}:{card.Id.Value}:{Guid.NewGuid():N}");
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError
            ? appended.Error
            : new BoardCardWritten(card with
            {
                Notes = Now(set.Notes, card.Notes),
                Priority = Now(set.Priority, card.Priority),
                Due = Now(set.Due, card.Due),
                Labels = Now(set.Labels, card.Labels),
                Agent = Now(set.Agent, card.Agent),
                UpdatedAt = entry.Envelope.OccurredAt,
            }, appended.Value.Sequence, Changed: true);
    }

    // the scrubbed text when it differs from the card's, else null
    private string? Changed(string? sent, string? kept)
    {
        var clean = sent is null ? null : scrubber.Scrub(sent.Trim());
        return clean is null || string.Equals(clean, kept ?? string.Empty, StringComparison.Ordinal) ? null : clean;
    }

    private static string? Now(string? set, string? kept) => set is null ? kept : set.Length == 0 ? null : set;
}
