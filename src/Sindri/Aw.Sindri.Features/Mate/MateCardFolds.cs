using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>Cards and their links as they stood when each event arrived, and the board events that wake the Mate.</summary>
internal static class MateCardFolds
{
    internal static Error? Added(MateScanFold fold) => fold.With<BoardCardAdded>(static (p, f) =>
    {
        if (p.PrimaryPr is { } pr)
        {
            f.Index.Set(MateScanSlot.Primary, p.Card.Value, BoardCardTarget.OfPr(pr));
        }
    });

    internal static Error? PrBound(MateScanFold fold) => fold.With<BoardCardPrBound>(static (p, f) =>
    {
        if (p.PrimaryPr is { } pr)
        {
            f.Index.Set(MateScanSlot.Primary, p.Card.Value, BoardCardTarget.OfPr(pr));
        }
        else
        {
            f.Index.Remove(MateScanSlot.Primary, p.Card.Value);
        }

        f.Offer(MateEventKind.PrBound, p.Card, p.PrimaryPr, p.PrimaryPr is null ? "unbound" : "bound");
    });

    internal static Error? Linked(MateScanFold fold) => fold.With<BoardCardLinked>(static (p, f) =>
    {
        if (BoardCardTarget.Of(p.Kind, p.Reference) is not { } target)
        {
            return;
        }

        if (p.Kind == BoardCardLinkKind.Pr)
        {
            f.Index.Set(MateScanSlot.Link, target + "\n" + p.Card.Value, p.Card.Value);
        }
        else if (p.Kind == BoardCardLinkKind.Run && f.Index.Get(MateScanSlot.Run, p.Reference) is null)
        {
            f.Index.Set(MateScanSlot.Run, p.Reference, p.Card.Value);
        }
    });

    internal static Error? Removed(MateScanFold fold) => fold.With<BoardCardRemoved>(static (p, f) =>
    {
        f.Index.Remove(MateScanSlot.Primary, p.Card.Value);
        f.Index.RemoveValue(MateScanSlot.Link, p.Card.Value);
        f.Index.RemoveValue(MateScanSlot.Run, p.Card.Value);
    });

    internal static Error? Conflicted(MateScanFold fold) => fold.With<BoardCardLinkConflicted>(static (p, f) =>
        f.Offer(MateEventKind.LinkConflicted, p.Card, BoardCardTarget.Of(p.Kind, p.Reference), "conflict"));

    internal static Error? Moved(MateScanFold fold) => fold.With<BoardCardMoved>(static (p, f) =>
        f.Offer(MateEventKind.CardMoved, p.Card, p.Run?.Value, p.Archived ? "archived" : null));

    // a move that happened is the card's own 'board.card.moved'; only a card left where it was is news here
    internal static Error? Settled(MateScanFold fold) => fold.With<BoardBindingSettled>(static (p, f) =>
    {
        if (!p.Moved)
        {
            var known = BoardAutoMoveReasons.Text(p.Reason, p.Column) is not null
                || p.Reason is BoardAutoMoveReasons.AutoMoveOff or BoardAutoMoveReasons.CardGone or BoardAutoMoveReasons.AlreadyThere;
            f.Offer(MateEventKind.MoveBlocked, p.Card, p.Run?.Value, known ? p.Reason : "other");
        }
    });

    // why: a pull request wakes the Mate only when a card linked it at the time the change was seen
    internal static Error? Observed(MateScanFold fold)
    {
        var payload = fold.Events.Payload<BoardPrObserved>(fold.Recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var p = payload.Value;
        MateEventKind? kind = p.Kind switch
        {
            "merged" => MateEventKind.PrMerged,
            "review" => MateEventKind.PrReview,
            "checks" => MateEventKind.PrChecks,
            "conflict" => MateEventKind.PrConflict,
            _ => null,
        };
        var pr = BoardPr.Format(p.Repo, p.Number);
        var target = BoardCardTarget.OfPr(pr);
        var card = fold.Index.FirstWithPrefix(MateScanSlot.Link, target + "\n") ?? fold.Index.KeyOf(MateScanSlot.Primary, target);
        if (kind is { } known && card is not null)
        {
            fold.Offer(known, BoardCardId.From(card), pr, p.Outcome);
        }

        return null;
    }
}
