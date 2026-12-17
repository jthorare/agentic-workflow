using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>The link write of <see cref="BoardCards"/>.</summary>
internal sealed partial class BoardCards
{
    public async ValueTask<Result<BoardCardWritten>> Link(BoardCardLinking link, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(link);
        if (held.Current is not { } grant)
        {
            return NotRunning();
        }

        var wanted = Wanted(link);
        if (wanted.IsError)
        {
            return wanted.Error;
        }

        for (var attempt = 0; attempt < Tries; attempt++)
        {
            var written = await LinkOnce(wanted.Value.Link, wanted.Value.Target, grant, cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return written.Error;
            }

            if (written.Value is { } done)
            {
                return done;
            }
        }

        return Raced(link.Card);
    }

    // the link with its reference as the target spells it and its note scrubbed, or why it can't be one
    private Result<(BoardCardLinking Link, string Target)> Wanted(BoardCardLinking link)
    {
        if (BoardCardTarget.Of(link.Kind, link.Reference) is not { } target)
        {
            return SindriErrors.InvalidInput.With(link.Kind == BoardCardLinkKind.Pr ? "a PR is named owner/name#42" : $"a reference is 1 to {BoardCardTarget.MaxRef} characters on one line");
        }

        if (link.Primary && link.Kind != BoardCardLinkKind.Pr)
        {
            return SindriErrors.InvalidInput.With("only a PR can be a card's primary PR");
        }

        var from = link.From is null ? null : Text(link.From, BoardCardRules.MaxNote);
        return link.From is not null && from is null
            ? SindriErrors.InvalidInput.With($"what the link is from is 1 to {BoardCardRules.MaxNote} characters on one line")
            : (link with { Reference = BoardCardTarget.Reference(target), From = from }, target);
    }

    // one read and one decision: the card, or null when the primary PR change lost its version to another writer
    private async ValueTask<Result<BoardCardWritten?>> LinkOnce(BoardCardLinking link, string target, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var read = await Current(link.Card, link.Version, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var card = read.Value;
        var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Target, target, cancellationToken).ConfigureAwait(false);
        if (lines.IsError)
        {
            return lines.Error;
        }

        var holder = await Holder(card, lines.Value, cancellationToken).ConfigureAwait(false);
        if (holder.IsError)
        {
            return holder.Error;
        }

        if (holder.Value is { } other)
        {
            return await Conflict(link, target, other, grant, cancellationToken).ConfigureAwait(false);
        }

        var linked = lines.Value.Any(l => l.Card == card.Id && l.IsHold()) ? Results.Success<long?>(value: null) : await Record(link, target, grant, cancellationToken).ConfigureAwait(false);
        if (linked.IsError)
        {
            return linked.Error;
        }

        return link.Primary ? await MakePrimary(card, link.Reference, linked.Value, grant, cancellationToken).ConfigureAwait(false) : new BoardCardWritten(card, linked.Value, linked.Value is not null);
    }

    // the link, keyed by the card and the target: the sequence it was recorded at, or null when an earlier delivery recorded it
    private async ValueTask<Result<long?>> Record(BoardCardLinking link, string target, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var key = $"{EventTypes.BoardCardLinked}:{link.Card.Value}:{BoardCardTarget.Kind(target)}:{Hash(target)}";
        var appended = await ledger.Append(events.Entry(EventTypes.BoardCardLinked, new BoardCardLinked(link.Card, link.Kind, link.Reference, link.From), key), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Results.Success<long?>(appended.Value.AlreadyRecorded ? null : appended.Value.Sequence);
    }

    // the PR becomes the card's primary PR at the next version; the PR it replaces stays in the history
    private async ValueTask<Result<BoardCardWritten?>> MakePrimary(BoardCardRow card, string pr, long? linked, LeaseGrant grant, CancellationToken cancellationToken)
    {
        if (string.Equals(card.PrimaryPr, pr, StringComparison.Ordinal))
        {
            return new BoardCardWritten(card, linked, linked is not null);
        }

        var bound = new BoardCardPrBound(card.Id, pr, card.Version + 1);
        var entry = events.Entry(EventTypes.BoardCardPrBound, bound, Versioned(EventTypes.BoardCardPrBound, card.Id, bound.Version));
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error
            : appended.Value.AlreadyRecorded ? Results.Success<BoardCardWritten?>(value: null)
            : new BoardCardWritten(card with { PrimaryPr = pr, Version = bound.Version, UpdatedAt = entry.Envelope.OccurredAt }, appended.Value.Sequence, Changed: true);
    }

    // records the conflict on the asking card (once per target and holder) and refuses the link
    private async ValueTask<Result<BoardCardWritten?>> Conflict(BoardCardLinking link, string target, BoardCardId holder, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var conflicted = new BoardCardLinkConflicted(link.Card, link.Kind, link.Reference, holder, link.From);
        var key = $"{EventTypes.BoardCardLinkConflicted}:{link.Card.Value}:{BoardCardTarget.Kind(target)}:{Hash(target)}:{holder.Value}";
        var appended = await ledger.Append(events.Entry(EventTypes.BoardCardLinkConflicted, conflicted, key), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError
            ? appended.Error
            : SindriErrors.CardLinkConflict.With(
                $"{target} is linked to the card {holder.Value}, which is other work. Nothing was merged: the conflict is on the card {link.Card.Value} (sindri board card show {link.Card.Value}).");
    }

    // the card that holds what these lines name, when it is other work
    private async ValueTask<Result<BoardCardId?>> Holder(BoardCardRow card, IReadOnlyList<BoardCardHistoryRow> lines, CancellationToken cancellationToken)
    {
        var cards = new Dictionary<string, BoardCardRow>(StringComparer.Ordinal);
        foreach (var id in lines.Where(l => l.Card != card.Id).Select(static l => l.Card).Distinct())
        {
            var other = await views.Get<BoardCardRow>(ViewNames.BoardCards, id.Value, cancellationToken).ConfigureAwait(false);
            if (other.IsError)
            {
                return other.Error;
            }

            if (other.Value is not null)
            {
                cards[id.Value] = other.Value;
            }
        }

        return BoardCardRules.Holder(card, lines, cards, long.MaxValue);
    }
}
