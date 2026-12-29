using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;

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

        var renamed = await Rename(read.Value, details.Title, grant, cancellationToken).ConfigureAwait(false);
        return renamed.IsError ? renamed.Error : await Fill(renamed.Value, details, grant, cancellationToken).ConfigureAwait(false);
    }

    // why: the title goes first, so a refused one writes nothing
    private async ValueTask<Result<BoardCardWritten>> Rename(BoardCardRow card, string? sent, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var kept = new BoardCardWritten(card, Sequence: null, Changed: false);
        if (sent is null)
        {
            return kept;
        }

        if (Text(sent, BoardCardRules.MaxTitle) is not { } title)
        {
            return SindriErrors.InvalidInput.With($"a card title is 1 to {BoardCardRules.MaxTitle} characters on one line");
        }

        if (BoardCardRules.Update(card, title, issueKey: null) is not { } update)
        {
            return kept;
        }

        var linear = await BoardCardStanding.FollowsLinear(views, card, cancellationToken).ConfigureAwait(false);
        if (linear.IsError || linear.Value)
        {
            return linear.IsError ? linear.Error : SindriErrors.InvalidInput.With("this card's title comes from its Linear issue; rename the issue in Linear");
        }

        var written = await UpdateCard(card, update with { Renamed = true }, grant, cancellationToken).ConfigureAwait(false);
        return written.IsError ? written.Error : written.Value ?? kept;
    }

    private async ValueTask<Result<BoardCardWritten>> Fill(BoardCardWritten renamed, BoardCardDetailing details, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var card = renamed.Card;
        var set = new BoardCardDetailsSet(card.Id, Changed(details.Notes, card.Notes), Changed(details.Priority, card.Priority), Changed(details.Due, card.Due), Changed(details.Labels, card.Labels), Changed(details.Agent, card.Agent));
        if (set is { Notes: null, Priority: null, Due: null, Labels: null, Agent: null })
        {
            return renamed;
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
