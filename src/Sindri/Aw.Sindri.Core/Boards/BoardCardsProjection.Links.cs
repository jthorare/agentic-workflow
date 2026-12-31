using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Boards;

/// <summary>The link folds of <see cref="BoardCardsProjection"/>: a link, a primary PR and a recorded conflict.</summary>
internal sealed partial class BoardCardsProjection
{
    private async ValueTask<Result<Unit>> Linked(Fold fold)
    {
        var payload = events.Payload<BoardCardLinked>(fold.Recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var p = payload.Value;
        var held = await fold.Card(p.Card).ConfigureAwait(false);
        if (held.IsError || held.Value is not { } card || BoardCardTarget.Of(p.Kind, p.Reference) is not { } target)
        {
            return held.IsError ? held.Error : Unit.Value;
        }

        // why: each board may have its own card of an issue, so a Linear issue a card stands for is never held against another card
        var holder = p.Kind == BoardCardLinkKind.Source ? Results.Success<BoardCardId?>(value: null) : await Holder(fold, card, target).ConfigureAwait(false);
        if (holder.IsError)
        {
            return holder.Error;
        }

        return holder.Value is { } other
            ? await fold.Put(WithConflict(card, target, other, fold.At, p.From), fold.Line(card, BoardCardChange.LinkConflict) with { Target = target, HeldBy = other, From = p.From }).ConfigureAwait(false)
            : await fold.Put(WithoutConflict(card, target), fold.Line(card, BoardCardChange.Linked) with { Target = target, From = p.From }).ConfigureAwait(false);
    }

    // the primary PR: set, replaced (the old one stays in the history) or taken away; a PR another card holds is a conflict and the card keeps the PR it had
    private async ValueTask<Result<Unit>> PrBound(Fold fold)
    {
        var payload = events.Payload<BoardCardPrBound>(fold.Recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var p = payload.Value;
        var held = await fold.Card(p.Card).ConfigureAwait(false);
        if (held.IsError || held.Value is not { } card)
        {
            return held.IsError ? held.Error : Unit.Value;
        }

        var moved = card with
        {
            Version = Math.Max(card.Version, p.Version),
            UpdatedAt = fold.At,
            ProofSummary = card.ProofSummary?.Rebound(card.PrimaryPr, p.PrimaryPr),
        };
        var replaced = string.Equals(card.PrimaryPr, p.PrimaryPr, StringComparison.Ordinal) ? null : card.PrimaryPr;
        if (p.PrimaryPr is null)
        {
            return await fold.Put(moved with { PrimaryPr = null }, fold.Line(card, BoardCardChange.Primary) with { Replaced = replaced }).ConfigureAwait(false);
        }

        var target = BoardCardTarget.OfPr(p.PrimaryPr);
        var holder = await Holder(fold, card, target).ConfigureAwait(false);
        if (holder.IsError)
        {
            return holder.Error;
        }

        return holder.Value is { } other
            ? await fold.Put(WithConflict(moved, target, other, fold.At, from: null), fold.Line(card, BoardCardChange.LinkConflict) with { Target = target, HeldBy = other }).ConfigureAwait(false)
            : await fold.Put(WithoutConflict(moved, target) with { PrimaryPr = p.PrimaryPr }, fold.Line(card, BoardCardChange.Primary) with { Target = target, Replaced = replaced }).ConfigureAwait(false);
    }

    // a conflict the writer saw and recorded: it shows on the asking card
    private async ValueTask<Result<Unit>> Conflicted(Fold fold)
    {
        var payload = events.Payload<BoardCardLinkConflicted>(fold.Recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var p = payload.Value;
        var held = await fold.Card(p.Card).ConfigureAwait(false);
        if (held.IsError || held.Value is not { } card || BoardCardTarget.Of(p.Kind, p.Reference) is not { } target)
        {
            return held.IsError ? held.Error : Unit.Value;
        }

        return await fold.Put(WithConflict(card, target, p.HeldBy, fold.At, p.From), fold.Line(card, BoardCardChange.LinkConflict) with { Target = target, HeldBy = p.HeldBy, From = p.From }).ConfigureAwait(false);
    }

    // the card that holds the target, by the lines recorded before this event
    private static async ValueTask<Result<BoardCardId?>> Holder(Fold fold, BoardCardRow card, string target)
    {
        var lines = await fold.Rows.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Target, target, fold.Cancellation).ConfigureAwait(false);
        if (lines.IsError)
        {
            return lines.Error;
        }

        var cards = new Dictionary<string, BoardCardRow>(StringComparer.Ordinal);
        foreach (var id in lines.Value.Where(l => l.Card != card.Id).Select(static l => l.Card).Distinct())
        {
            var other = await fold.Card(id).ConfigureAwait(false);
            if (other.IsError)
            {
                return other.Error;
            }

            if (other.Value is not null)
            {
                cards[id.Value] = other.Value;
            }
        }

        return BoardCardRules.Holder(card, lines.Value, cards, fold.Recorded.Sequence);
    }

    private static BoardCardRow WithConflict(BoardCardRow card, string target, BoardCardId heldBy, DateTimeOffset at, string? from)
    {
        var open = card.Conflicts ?? [];
        return open.Any(c => string.Equals(c.Target, target, StringComparison.Ordinal) && c.HeldBy == heldBy) ? card : card with { Conflicts = [.. open, new BoardCardConflict(target, heldBy, at, from)] };
    }

    // getting the link ends the conflict about it
    private static BoardCardRow WithoutConflict(BoardCardRow card, string target)
    {
        if (card.Conflicts is not { Count: > 0 } open || !open.Any(c => string.Equals(c.Target, target, StringComparison.Ordinal)))
        {
            return card;
        }

        BoardCardConflict[] left = [.. open.Where(c => !string.Equals(c.Target, target, StringComparison.Ordinal))];
        return card with { Conflicts = left.Length == 0 ? null : left };
    }
}
