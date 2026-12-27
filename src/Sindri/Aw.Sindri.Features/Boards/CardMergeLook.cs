using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Finds a card's one pull request and says what keeps it from merging.</summary>
/// <param name="pulls">The forge.</param>
/// <param name="receipts">The review receipts.</param>
/// <param name="views">The boards.</param>
/// <param name="seats">Where a card's open question shows.</param>
internal sealed class CardMergeLook(IPullRequests pulls, IReviewReceipts receipts, IViewReader views, ICardSeats seats)
{
    /// <summary>The card's one open pull request; with none open, the one that merged at <paramref name="head"/>.</summary>
    internal async ValueTask<Result<CardMergeTarget>> Find(BoardCardDetail detail, string? head, CancellationToken cancellationToken)
    {
        var open = new List<CardMergeTarget>();
        CardMergeTarget? merged = null;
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
        }

        return open switch
        {
            [var one] => one,
            [] when merged is not null => merged,
            [] => SindriErrors.MergeNotReady.With("The card has no open pull request; nothing was merged"),
            _ => SindriErrors.MergeNotReady.With("The card has more than one open pull request; nothing was merged (fix: merge them on GitHub)"),
        };
    }

    internal static bool IsMergedAt(PullView view, string? head) =>
        view.State == PullState.Merged && string.Equals(view.HeadSha, head, StringComparison.OrdinalIgnoreCase);

    /// <summary>The review that lets this head merge ('approved' or 'reviewed'), or why it can't merge now.</summary>
    internal async ValueTask<Result<string?>> Clear(CardMergeTarget pull, CancellationToken cancellationToken)
    {
        _ = (views, seats);
        if (Blocker(pull.View) is { } blocker)
        {
            return blocker;
        }

        var review = await Review(pull, cancellationToken).ConfigureAwait(false);

        // why: the owner's rule on issue 6029, "it merges once the review and the tests are done, or says why not"; to allow a press without a review, drop this
        if (review.IsSuccess && review.Value is null)
        {
            return SindriErrors.MergeReviewHeld.With("The review is not done; nothing was merged");
        }

        return review;
    }

    // why: only a review of this very head counts
    private async ValueTask<Result<string?>> Review(CardMergeTarget pull, CancellationToken cancellationToken)
    {
        if (string.Equals(pull.View.ReviewDecision, "CHANGES_REQUESTED", StringComparison.Ordinal))
        {
            return NoReview();
        }

        var seen = await pulls.Observe(pull.Link, cancellationToken).ConfigureAwait(false);
        if (seen.IsError)
        {
            return seen.Error;
        }

        if (!string.Equals(seen.Value.Target.Head, pull.View.HeadSha, StringComparison.OrdinalIgnoreCase))
        {
            return NoReview();
        }

        if (string.Equals(pull.View.ReviewDecision, "APPROVED", StringComparison.Ordinal) && Approves(seen.Value.Reviews, pull.View.HeadSha))
        {
            return "approved";
        }

        return await Receipted(pull.Link, seen.Value.Target, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<string?>> Receipted(string link, ObservedPullTarget target, CancellationToken cancellationToken)
    {
        var receipt = await receipts.Newest(target.RepoId, target.Number, cancellationToken).ConfigureAwait(false);
        if (receipt.IsError)
        {
            return receipt.Error;
        }

        if (receipt.Value is null)
        {
            return NoReview();
        }

        var files = await pulls.Files(link, cancellationToken).ConfigureAwait(false);
        if (files.IsError)
        {
            return files.Error;
        }

        return ReviewReadiness.Reviewed(receipt, target, PullDiff.Digest(files.Value)) ? "reviewed" : NoReview();
    }

    // why: each reviewer's latest decision counts; a comment takes nothing back
    private static bool Approves(IReadOnlyList<ObservedPullReview> reviews, string head) =>
        reviews
            .Where(static r => !string.Equals(r.State, "COMMENTED", StringComparison.Ordinal) && !string.Equals(r.State, "PENDING", StringComparison.Ordinal))
            .GroupBy(static r => r.Author.AccountId)
            .Select(static g => g.Last())
            .Any(r => string.Equals(r.State, "APPROVED", StringComparison.Ordinal) && string.Equals(r.Commit, head, StringComparison.OrdinalIgnoreCase));

    private static Result<string?> NoReview() => Results.Success<string?>(value: null);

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
        PullChecksState.Failing => NotReady("A check failed"),
        PullChecksState.Pending => NotReady("Its checks are still running"),
        _ => NotReady("GitHub reports no state for its checks"),
    };

    private static Error NotReady(string why) => SindriErrors.MergeNotReady.With(why + "; nothing was merged");
}
