using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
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
        if (link.Kind == BoardCardLinkKind.Source)
        {
            return SindriErrors.InvalidInput.With("only a Linear sync records the issue a card stands for");
        }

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

        var holder = await Holder(views, card, lines.Value, cancellationToken).ConfigureAwait(false);
        if (holder.IsError)
        {
            return holder.Error;
        }

        if (holder.Value is { } other)
        {
            return await Conflict(link, target, other, grant, cancellationToken).ConfigureAwait(false);
        }

        var write = new LinkTarget(link, target, grant);
        var alreadyLinked = AlreadyLinked(lines.Value, card.Id, link.From);
        return link.Primary
            ? await LinkPrimary(card, write, alreadyLinked, cancellationToken).ConfigureAwait(false)
            : await LinkOnly(card, write, alreadyLinked, cancellationToken).ConfigureAwait(false) is var linked && linked is { IsError: false, Value: { } done }
                ? await KeyFromIssue(done, link, grant, cancellationToken).ConfigureAwait(false)
                : linked;
    }

    // an issue URL linked as evidence names the issue of a card that has none (issue 5809)
    private async ValueTask<Result<BoardCardWritten?>> KeyFromIssue(BoardCardWritten written, BoardCardLinking link, LeaseGrant grant, CancellationToken cancellationToken)
    {
        if (link.Kind != BoardCardLinkKind.Evidence || written.Card.IssueKey is not null)
        {
            return written;
        }

        var board = await views.Get<BoardRow>(ViewNames.Boards, written.Card.Board.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError || GitHubIssueKey.OfUrl(link.Reference, board.Value?.Repo) is not { } key)
        {
            return board.IsError ? board.Error : written;
        }

        var updated = await UpdateCard(written.Card, new BoardCardUpdated(written.Card.Id, written.Card.Title, key, written.Card.Version), grant, cancellationToken).ConfigureAwait(false);
        return updated.IsError || updated.Value is null ? updated : updated.Value with { Sequence = updated.Value.Sequence ?? written.Sequence };
    }

    private static bool AlreadyLinked(IReadOnlyList<BoardCardHistoryRow> lines, BoardCardId card, string? from) =>
        lines.Any(l => l.Card == card && (from is null ? l.IsHold() : l.Change == BoardCardChange.Linked));

    // claims the next version with the primary PR first so a stale Version or lost race leaves no orphaned link behind
    private async ValueTask<Result<BoardCardWritten?>> LinkPrimary(BoardCardRow card, LinkTarget write, bool alreadyLinked, CancellationToken cancellationToken)
    {
        var primary = await MakePrimary(card, write.Link.Reference, write.Grant, cancellationToken).ConfigureAwait(false);
        if (primary.IsError || primary.Value is not { } bound)
        {
            return primary;
        }

        if (alreadyLinked)
        {
            return bound;
        }

        var linked = await Record(write.Link, write.Target, write.Grant, cancellationToken).ConfigureAwait(false);
        return linked.IsError
            ? linked.Error
            : bound with { Sequence = linked.Value ?? bound.Sequence, Changed = bound.Changed || linked.Value is not null };
    }

    private async ValueTask<Result<BoardCardWritten?>> LinkOnly(BoardCardRow card, LinkTarget write, bool alreadyLinked, CancellationToken cancellationToken)
    {
        if (alreadyLinked)
        {
            return write.Link.Kind == BoardCardLinkKind.Session
                ? await Choose(card, write, cancellationToken).ConfigureAwait(false)
                : new BoardCardWritten(card, Sequence: null, Changed: false);
        }

        var linked = await Record(write.Link, write.Target, write.Grant, cancellationToken).ConfigureAwait(false);
        return linked.IsError ? linked.Error : new BoardCardWritten(card, linked.Value, linked.Value is not null);
    }

    // why: a person who links an agent the card holds already picks it for the replies (issue 6393), so that pick is recorded; a repeat of the newest pick is not
    private async ValueTask<Result<BoardCardWritten?>> Choose(BoardCardRow card, LinkTarget write, CancellationToken cancellationToken)
    {
        var history = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        var links = history.Value.Where(CardSessionLinks.IsLink).ToList();
        var picked = links.Where(static l => CardSessionLinks.ByPerson(l.Actor)).MaxBy(static l => l.Sequence);
        // why: the newest link's sequence makes one pick per state of the card, so picking the first agent again after the second is a new event
        var key = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{LinkKey(write.Link.Card, write.Target)}:{links.Select(static l => l.Sequence).DefaultIfEmpty().Max()}");
        var entry = events.Entry(EventTypes.BoardCardLinked, new BoardCardLinked(write.Link.Card, write.Link.Kind, write.Link.Reference, write.Link.From), key);
        if (!CardSessionLinks.ByPerson(entry.Envelope.Actor) || string.Equals(picked?.Target, write.Target, StringComparison.Ordinal))
        {
            return new BoardCardWritten(card, Sequence: null, Changed: false);
        }

        var appended = await ledger.Append(entry, write.Grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError
            ? appended.Error
            : new BoardCardWritten(card, appended.Value.AlreadyRecorded ? null : appended.Value.Sequence, !appended.Value.AlreadyRecorded);
    }

    private static string LinkKey(BoardCardId card, string target) => $"{EventTypes.BoardCardLinked}:{card.Value}:{BoardCardTarget.Kind(target)}:{Hash(target)}";

    // the link, keyed by the card and the target: the sequence it was recorded at, or null when an earlier delivery recorded it
    private async ValueTask<Result<long?>> Record(BoardCardLinking link, string target, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var appended = await ledger.Append(events.Entry(EventTypes.BoardCardLinked, new BoardCardLinked(link.Card, link.Kind, link.Reference, link.From), LinkKey(link.Card, target)), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Results.Success<long?>(appended.Value.AlreadyRecorded ? null : appended.Value.Sequence);
    }

    // the PR becomes the card's primary PR at the next version; the PR it replaces stays in the history
    private async ValueTask<Result<BoardCardWritten?>> MakePrimary(BoardCardRow card, string pr, LeaseGrant grant, CancellationToken cancellationToken)
    {
        if (string.Equals(card.PrimaryPr, pr, StringComparison.Ordinal))
        {
            return new BoardCardWritten(card, Sequence: null, Changed: false);
        }

        var bound = new BoardCardPrBound(card.Id, pr, card.Version + 1);
        var entry = events.Entry(EventTypes.BoardCardPrBound, bound, Versioned(card.Id, bound.Version));
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error
            : appended.Value.AlreadyRecorded ? Results.Success<BoardCardWritten?>(value: null)
            : new BoardCardWritten(card with
            {
                PrimaryPr = pr,
                ProofSummary = card.ProofSummary?.Rebound(card.PrimaryPr, pr),
                Version = bound.Version,
                UpdatedAt = entry.Envelope.OccurredAt,
            },
                appended.Value.Sequence, Changed: true);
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
    internal static async ValueTask<Result<BoardCardId?>> Holder(
        IBoardViewReader views, BoardCardRow card, IReadOnlyList<BoardCardHistoryRow> lines, CancellationToken cancellationToken)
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

    // pre-checks whether another work's card already holds 'pr' before Upsert writes, returning the target's history lines for AttachPrimaryPr
    private async ValueTask<Result<IReadOnlyList<BoardCardHistoryRow>>> CheckPrimaryPrFree(BoardCardRow candidate, string pr, CancellationToken cancellationToken)
    {
        var target = BoardCardTarget.OfPr(pr);
        var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Target, target, cancellationToken).ConfigureAwait(false);
        if (lines.IsError)
        {
            return lines.Error;
        }

        var holder = await Holder(views, candidate, lines.Value, cancellationToken).ConfigureAwait(false);
        if (holder.IsError)
        {
            return holder.Error;
        }

        return holder.Value is { } other
            ? SindriErrors.CardLinkConflict.With($"{target} is linked to the card {other.Value}, which is other work. Nothing was created or merged.")
            : Results.Success(lines.Value);
    }

    // binds 'pr' as the card's primary PR after Upsert writes, preserving Upsert's Changed and Sequence when 'pr' was already primary
    private async ValueTask<Result<BoardCardWritten?>> AttachPrimaryPr(BoardCardWritten written, string pr, IReadOnlyList<BoardCardHistoryRow> lines, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var target = BoardCardTarget.OfPr(pr);
        var write = new LinkTarget(new BoardCardLinking(written.Card.Id, BoardCardLinkKind.Pr, pr, Primary: true), target, grant);
        var linked = await LinkPrimary(written.Card, write, AlreadyLinked(lines, written.Card.Id, from: null), cancellationToken).ConfigureAwait(false);
        return linked.IsError || linked.Value is not { } done
            ? linked
            : done with { Sequence = done.Sequence ?? written.Sequence, Changed = written.Changed || done.Changed };
    }

    private readonly record struct LinkTarget(BoardCardLinking Link, string Target, LeaseGrant Grant);
}
