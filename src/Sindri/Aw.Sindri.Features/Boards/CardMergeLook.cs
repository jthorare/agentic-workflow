using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Finds a card's one pull request and says what keeps it from merging.</summary>
/// <param name="pulls">The forge.</param>
/// <param name="receipts">The review receipts.</param>
/// <param name="views">The boards.</param>
/// <param name="seats">Where a card's open question shows.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardMergeLook(IPullRequests pulls, IReviewReceipts receipts, IBoardViewReader views, ICardSeats seats)
{
    /// <summary>The card's one open pull request; with none open, the one that merged at <paramref name="head"/>.</summary>
    internal async ValueTask<Result<CardMergeTarget>> Find(BoardCardDetail detail, string? head, CancellationToken cancellationToken)
    {
        var open = new List<CardMergeTarget>();
        CardMergeTarget? merged = null;
        string? done = null;
        string? closed = null;
        foreach (var pr in MergedCards.Linked(detail.History, detail.Card.PrimaryPr))
        {
            var link = PrWaitBlock.LinkOf(pr);
            var read = await pulls.Get(link, cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                return read.Error;   // why: an unread pull request may be the second open one
            }

            if (read.Value.State == PullState.Open)
            {
                open.Add(new CardMergeTarget(pr, link, read.Value));
            }
            else if (IsMergedAt(read.Value, head))
            {
                merged = new CardMergeTarget(pr, link, read.Value);
            }
            else if (read.Value.State == PullState.Merged)
            {
                done = pr;
            }
            else
            {
                closed = pr;
            }
        }

        return One(open, merged, done, closed);
    }

    // why: the one open pull request; with none open, what became of the others says why
    private static Result<CardMergeTarget> One(List<CardMergeTarget> open, CardMergeTarget? merged, string? done, string? closed) => open switch
    {
        [var one] => one,
        [] when merged is not null => merged,
        [] when done is not null => SindriErrors.MergeNotReady.With($"{done} is already merged"),
        [] when closed is not null => NotReady($"{closed} is closed"),
        [] => SindriErrors.MergeNotReady.With("The card has no open pull request; nothing was merged"),
        _ => SindriErrors.MergeNotReady.With("The card has more than one open pull request; nothing was merged (fix: merge them on GitHub)"),
    };

    internal static bool IsMergedAt(PullView view, string? head) =>
        view.State == PullState.Merged && string.Equals(view.HeadSha, head, StringComparison.OrdinalIgnoreCase);

    /// <summary>The review of this head ('approved', 'reviewed', 'none' or 'older'), or why it can't merge now.</summary>
    internal async ValueTask<Result<CardMergeReview>> Clear(BoardCardDetail detail, CardMergeTarget pull, CancellationToken cancellationToken)
    {
        var allowed = await CardAllows(detail, pull, cancellationToken).ConfigureAwait(false);
        if (allowed.IsError)
        {
            return allowed.Error;
        }

        if (Blocker(pull.View) is { } blocker)
        {
            return blocker;
        }

        if (string.Equals(pull.View.ReviewDecision, "CHANGES_REQUESTED", StringComparison.Ordinal))
        {
            return ChangesWereAskedFor();
        }

        var review = await Review(pull, cancellationToken).ConfigureAwait(false);
        return review is { IsError: false, Value.Unfinished: true } && OwnerWorkflowAuthority.Reviewed(detail, pull.View.HeadSha)
            ? new CardMergeReview("reviewed", Reviewer: null)
            : review;
    }

    // the card's own reasons: off automation, another repository's pull request, or a question that waits
    private async ValueTask<Result<Unit>> CardAllows(BoardCardDetail detail, CardMergeTarget pull, CancellationToken cancellationToken)
    {
        var card = detail.Card;
        if (card.HandsOff || card.Archived || card.Removed)
        {
            return SindriErrors.CardHandsOff.With("The card is hands-off or off its board; nothing was merged");
        }

        var here = await InBoardsRepository(card.Board, pull.Pr, cancellationToken).ConfigureAwait(false);
        return here.IsError ? here.Error : await NothingAsked(detail, cancellationToken).ConfigureAwait(false);
    }

    // why: a link takes any repository, and the merge runs with the owner's credential
    private async ValueTask<Result<Unit>> InBoardsRepository(BoardId id, string pr, CancellationToken cancellationToken)
    {
        var board = await views.Get<BoardRow>(ViewNames.Boards, id.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        if (board.Value?.Repo is not { } repo)
        {
            return SindriErrors.MergeNotReady.With("The card's board names no repository; nothing was merged (fix: merge it on GitHub, or use a board made with 'sindri board create <name> --repo <owner/name>')");
        }

        if (!pr.StartsWith(repo + "#", StringComparison.OrdinalIgnoreCase))
        {
            return NotReady("This pull request is not in the board's repository");
        }

        return Unit.Value;
    }

    private async ValueTask<Result<Unit>> NothingAsked(BoardCardDetail detail, CancellationToken cancellationToken)
    {
        var seat = await seats.Read(detail, cancellationToken).ConfigureAwait(false);
        if (seat.IsError)
        {
            return seat.Error;
        }

        if (seat.Value.Question is not null || string.Equals(seat.Value.State, "asking", StringComparison.Ordinal))
        {
            return SindriErrors.MergeQuestionOpen.With("The card has an open question; nothing was merged (fix: answer it first)");
        }

        return Unit.Value;
    }

    // why: the owner's own press merges a head without a finished review (2026-12-28), but never past a request for changes or a thread
    private async ValueTask<Result<CardMergeReview>> Review(CardMergeTarget pull, CancellationToken cancellationToken)
    {
        var seen = await pulls.Observe(pull.Link, cancellationToken).ConfigureAwait(false);
        if (seen.IsError)
        {
            return seen.Error;
        }

        // why: checks, threads and reviews of another head say nothing about this one
        if (!string.Equals(seen.Value.Target.Head, pull.View.HeadSha, StringComparison.OrdinalIgnoreCase))
        {
            return SindriErrors.MergeHeadMoved.With("The pull request changed while Sindri read it; nothing was merged (fix: look again, then press Merge)");
        }

        if ((OpenThreads(seen.Value) ?? ChangesAsked(seen.Value) ?? UnreadChecks(seen.Value) ?? NotAPass(seen.Value.Checks)) is { } stopped)
        {
            return stopped;
        }

        var decision = pull.View.ReviewDecision;
        var counts = string.IsNullOrEmpty(decision) || string.Equals(decision, "APPROVED", StringComparison.Ordinal);
        if (counts && Approver(seen.Value.Reviews, pull.View.HeadSha) is { } who)
        {
            return new CardMergeReview("approved", who);
        }

        return await Receipted(pull, seen.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<CardMergeReview>> Receipted(CardMergeTarget pull, ObservedPull seen, CancellationToken cancellationToken)
    {
        var target = seen.Target;
        var receipt = await receipts.Newest(target.RepoId, target.Number, cancellationToken).ConfigureAwait(false);
        if (receipt.IsError)
        {
            return receipt.Error;
        }

        var unfinished = new CardMergeReview(EarlierHeadReviewed(seen, receipt.Value) ? "older" : "none", Reviewer: null);
        if (receipt.Value is null)
        {
            return unfinished;
        }

        var files = await pulls.Files(pull.Link, cancellationToken).ConfigureAwait(false);
        if (files.IsError)
        {
            return files.Error;
        }

        // why: a receipt whose authors nothing proves may be the author's own, so it is no finished review
        return ReviewReadiness.Reviewed(receipt, target, PullDiff.Digest(files.Value)) ? new CardMergeReview("reviewed", Reviewer: null) : unfinished;
    }

    // an approval or a recorded review of a head before this one
    private static bool EarlierHeadReviewed(ObservedPull seen, ReviewReceipt? receipt) =>
        (receipt is not null && !string.Equals(receipt.Head, seen.Target.Head, StringComparison.OrdinalIgnoreCase))
        || seen.Reviews.Any(r => r.CanWrite && !r.Author.IsBot && string.Equals(r.State, "APPROVED", StringComparison.Ordinal) && !string.Equals(r.Commit, seen.Target.Head, StringComparison.OrdinalIgnoreCase));

    // why: a run or status that was not read may be a failed one
    private static Error? UnreadChecks(ObservedPull seen) =>
        seen.Gaps.Any(static g => string.Equals(g.Source, "check-runs", StringComparison.Ordinal) || string.Equals(g.Source, "statuses", StringComparison.Ordinal))
            ? SindriErrors.MergeNotReady.With("Sindri could not read every check; nothing was merged (fix: try again, or merge it on GitHub)")
            : null;

    // why: a repository without branch protection reports no decision, so each reviewer's latest one is read too; a comment takes nothing back
    private static Error? ChangesAsked(ObservedPull seen)
    {
        if (seen.Gaps.Any(static g => string.Equals(g.Source, "reviews", StringComparison.Ordinal)))
        {
            return SindriErrors.MergeReviewHeld.With("Sindri could not read every review; nothing was merged (fix: try again, or merge it on GitHub)");
        }

        return Latest(seen.Reviews).Any(static r => string.Equals(r.State, "CHANGES_REQUESTED", StringComparison.Ordinal))
            ? ChangesWereAskedFor()
            : null;
    }

    private static Error ChangesWereAskedFor() => SindriErrors.MergeReviewHeld.With("Changes were asked for; nothing was merged");

    private static IEnumerable<ObservedPullReview> Latest(IReadOnlyList<ObservedPullReview> reviews) =>
        reviews
            .Where(static r => !string.Equals(r.State, "COMMENTED", StringComparison.Ordinal) && !string.Equals(r.State, "PENDING", StringComparison.Ordinal))
            .GroupBy(static r => r.Author.AccountId)
            .Select(static g => g.Last());

    // why: anybody may approve on a public repository
    private static string? Approver(IReadOnlyList<ObservedPullReview> reviews, string head) =>
        Latest([.. reviews.Where(static r => r.CanWrite && !r.Author.IsBot)])
            .FirstOrDefault(r => string.Equals(r.State, "APPROVED", StringComparison.Ordinal) && string.Equals(r.Commit, head, StringComparison.OrdinalIgnoreCase))?.Author.Login;

    // why: a thread that was not read may be open, and a rate limit ends the reading before the threads with no gap of their own
    private static Error? OpenThreads(ObservedPull seen)
    {
        if (seen.Gaps.Any(static g => string.Equals(g.Kind, "RateLimited", StringComparison.Ordinal) || string.Equals(g.Source, "threads", StringComparison.Ordinal) || string.Equals(g.Source, "inline-comments", StringComparison.Ordinal)))
        {
            return SindriErrors.MergeReviewHeld.With("Sindri could not read every review thread; nothing was merged (fix: try again, or merge it on GitHub)");
        }

        return seen.UnresolvedThreads.Count switch
        {
            0 => null,
            1 => SindriErrors.MergeReviewHeld.With("1 review thread is not resolved; nothing was merged (fix: resolve it on GitHub)"),
            var open => SindriErrors.MergeReviewHeld.With(string.Create(CultureInfo.InvariantCulture, $"{open} review threads are not resolved; nothing was merged (fix: resolve them on GitHub)")),
        };
    }

    private static readonly string[] _harmless = ["success", "neutral", "skipped"];

    // why: a skipped or stale check ran nothing, so the forge's 'passing' is not enough. Of the runs a newer one replaced, only a cancelled one is left out:
    // a failed or unfinished one still refuses, although the card's check state counts the newest run only, so the refusal names the check
    private static Error? NotAPass(IReadOnlyList<ObservedPullCheck> checks)
    {
        var counted = checks.Where(static c => !(c.Replaced && string.Equals(c.Conclusion, "cancelled", StringComparison.Ordinal))).ToList();
        if (counted.Find(static c => !_harmless.Contains(c.Conclusion, StringComparer.Ordinal)) is { } stops)
        {
            return NotReady($"The check '{stops.Name}' did not finish as a pass ({stops.Conclusion})");
        }

        return counted.Exists(static c => string.Equals(c.Conclusion, "success", StringComparison.Ordinal)) ? null : NotReady("No check of this head ran to a pass");
    }

    private static Error? Blocker(PullView view)
    {
        if (view.Draft)
        {
            return NotReady("This pull request is a draft");
        }

        if (view.Mergeable != true)
        {
            return NotReady(view.Mergeable is null ? "GitHub has not said yet whether it merges cleanly; try again" : "It has a conflict with its base branch");
        }

        return Checks(view);
    }

    // why: only a green run of this very head counts; no checks at all says nothing about it
    private static Error? Checks(PullView view) => view.Checks.State switch
    {
        PullChecksState.None => NotReady("This pull request has no checks"),
        _ when !string.Equals(view.Checks.Sha, view.HeadSha, StringComparison.OrdinalIgnoreCase) => NotReady("Its checks have not run on this head yet"),
        PullChecksState.Passing => null,
        PullChecksState.Failing => NotReady(view.Checks.Failing is [{ Length: > 0 } name, ..] ? $"The check '{name}' did not finish as a pass" : "A check failed"),
        PullChecksState.Pending => NotReady("Its checks are still running"),
        _ => NotReady("GitHub reports no state for its checks"),
    };

    private static Error NotReady(string why) => SindriErrors.MergeNotReady.With(why + "; nothing was merged");
}
