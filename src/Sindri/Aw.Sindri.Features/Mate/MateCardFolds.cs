using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>Cards and their links as they stood when each event arrived, and the board events that wake the Mate.</summary>
internal static class MateCardFolds
{
    // the reasons with no text of their own that are still known words
    private static readonly string[] _quietReasons = [BoardAutoMoveReasons.AutoMoveOff, BoardAutoMoveReasons.PullRequestOpen, BoardAutoMoveReasons.PullRequestOld, BoardAutoMoveReasons.CardGone, BoardAutoMoveReasons.AlreadyThere];

    // why: a card holds every pull request it was added with, bound to or linked to, a replaced one too, as its history shows (BoardCardHistoryRow.IsHold)
    internal static Error? Added(MateScanFold fold) => fold.With<BoardCardAdded>(static (p, f) =>
    {
        if (p.PrimaryPr is { } pr)
        {
            Hold(f, BoardCardTarget.OfPr(pr), p.Card);
        }
    });

    internal static Error? PrBound(MateScanFold fold) => fold.With<BoardCardPrBound>(static (p, f) =>
    {
        if (p.PrimaryPr is { } pr)
        {
            Hold(f, BoardCardTarget.OfPr(pr), p.Card);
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
            Hold(f, target, p.Card);
        }
        else if (p.Kind == BoardCardLinkKind.Run && f.Index.Get(MateScanSlot.Run, p.Reference) is null)
        {
            f.Index.Set(MateScanSlot.Run, p.Reference, p.Card.Value);
        }
    });

    internal static Error? Removed(MateScanFold fold) => fold.With<BoardCardRemoved>(static (p, f) =>
    {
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
        // why: a red base branch holds every red card at once, and no move is waited for
        if (!p.Moved && p.Reason is not (BoardAutoMoveReasons.MainRed or BoardAutoMoveReasons.MainRedOver or BoardAutoMoveReasons.MainRedGaveUp or BoardAutoMoveReasons.MainRedCleared))
        {
            var known = BoardAutoMoveReasons.Text(p.Reason, p.Column, p.Detail) is not null
                || _quietReasons.Contains(p.Reason, StringComparer.Ordinal);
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
        if (string.Equals(p.Kind, "updated", StringComparison.Ordinal))
        {
            return null;   // A head refresh is not a request for Mate to act.
        }

        MateEventKind? kind = p.Kind switch
        {
            "merged" => MateEventKind.PrMerged,
            "review" => MateEventKind.PrReview,
            "checks" => MateEventKind.PrChecks,
            "conflict" => MateEventKind.PrConflict,
            _ => null,
        };
        if (kind is not { } known)
        {
            return SindriErrors.MateScanFailed.With(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the record at {fold.Recorded.Sequence} names an unknown pull request change"));
        }

        var pr = BoardPr.Format(p.Repo, p.Number);
        if (fold.Index.FirstWithPrefix(MateScanSlot.Link, BoardCardTarget.OfPr(pr) + "\n") is { } card)
        {
            fold.Offer(known, BoardCardId.From(card), pr, p.Outcome);
        }

        return null;
    }

    private static void Hold(MateScanFold fold, string target, BoardCardId card) => fold.Index.Set(MateScanSlot.Link, target + "\n" + card.Value, card.Value);
}
