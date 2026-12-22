using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.GetReviewPage;

/// <summary>
/// The PR page's cache (spec §6.2 "Cache"): the page snapshot per head, and the head's list summary that the Reviews list reads (so a page read refreshes the row it came from).
/// A page whose threads couldn't be read never replaces one of the same head that has them.
/// When the forge can't be reached the newest cached page answers with an offline note; with none cached the answer is SND-REVIEW-503.
/// </summary>
/// <param name="pages">The page snapshots.</param>
/// <param name="summaries">The per-head summaries.</param>
/// <param name="status">How fresh the views are.</param>
/// <param name="clock">The clock.</param>
internal sealed class ReviewPageCache(IReviewPages pages, IReviewSummaries summaries, IProjectorStatus status, TimeProvider clock)
{
    internal async ValueTask Save(ReviewPullRef pull, ReviewPageModel page, ReviewPageFacts facts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Threads.Ok || !await HasThreads(pull, facts.Pr.HeadSha, cancellationToken).ConfigureAwait(false))
        {
            _ = await pages.Write(pull, page, cancellationToken).ConfigureAwait(false);
        }

        var stored = await summaries.Read(pull, facts.Pr.HeadSha, cancellationToken).ConfigureAwait(false);
        var before = stored.IsSuccess ? stored.Value : null;
        _ = await summaries.Write(pull, KeepFirstSeen(before, Summary(page, facts, before?.RequiredOpen)), cancellationToken).ConfigureAwait(false);
    }

    // Whether the cached page of this head was built from threads that could be read.
    private async ValueTask<bool> HasThreads(ReviewPullRef pull, string headSha, CancellationToken cancellationToken)
    {
        var cached = await pages.Read(pull, headSha, cancellationToken).ConfigureAwait(false);
        return cached.IsSuccess && cached.Value is { } hit
            && !hit.Page.Panels.Any(static p => string.Equals(p.Key, "conversation", StringComparison.Ordinal) && string.Equals(p.State, "error", StringComparison.Ordinal));
    }

    // A head whose CI roll-up hasn't changed keeps the time it was first summarised, so a page read doesn't restart "red for 3 d" on the Projects page (#4333).
    private static ReviewSummary KeepFirstSeen(ReviewSummary? before, ReviewSummary summary) =>
        before is not null && before.Ci == summary.Ci ? summary with { At = before.At, FailedAt = summary.FailedAt ?? before.FailedAt } : summary;

    internal async ValueTask<ReviewGuide?> GuideForHead(ReviewPullRef pull, string headSha, string? expectedModel, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(expectedModel))
        {
            return null;
        }

        var cached = await pages.Read(pull, headSha, cancellationToken).ConfigureAwait(false);
        return cached.IsSuccess
            && cached.Value is { Page.Guide: { } guide }
            && string.Equals(guide.Source, "jev", StringComparison.Ordinal)
            && string.Equals(guide.Model, expectedModel, StringComparison.Ordinal)
            ? guide
            : null;
    }

    internal async ValueTask<Result<ReviewPageModel>> Offline(ReviewPullRef pull, string? refusedCode, CancellationToken cancellationToken)
    {
        var refused = refusedCode is null ? string.Empty : $". GitHub refused: {refusedCode}";
        var cached = await pages.Newest(pull, cancellationToken).ConfigureAwait(false);
        return cached.IsSuccess && cached.Value is { } hit
            ? hit.Page with { AsOf = status.Current.AsOf, Offline = new ReviewPageOffline(hit.CachedAt, "as of " + hit.CachedAt.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture) + ", the PR may have moved" + refused) }
            : SindriErrors.ReviewOfflineUncached.With("Offline, and this PR isn't cached yet" + refused);
    }

    private ReviewSummary Summary(ReviewPageModel page, ReviewPageFacts facts, int? keptOpen)
    {
        var panel = page.Panels.FirstOrDefault(static p => string.Equals(p.Key, "requiredChecks", StringComparison.Ordinal));
        var (known, open) = Known(panel);
        var ci = facts.Runs.Ok ? RequiredChecks.RollUp(facts.Runs.Value, facts.Pr.HeadSha) : ReviewCi.None;
        var failedAt = ci == ReviewCi.Fail && facts.Runs.Ok ? RequiredChecks.OldestFailure(facts.Runs.Value, facts.Pr.HeadSha) : null;   // #4506: when the failing check completed
        return new ReviewSummary(facts.Pr.HeadSha, ci, ReviewSummary.RequiredOpenFor(known, open, keptOpen), clock.GetUtcNow(), failedAt, known);
    }

    // why: the builder attaches an empty row list to both the "empty" and the "error" panel, so only a "ready" panel's rows are a decided count (#5066)
    private static (RequiredChecksKnown Known, int Open) Known(ReviewPagePanel? panel) => panel switch
    {
        { State: "ready", Data: RequiredChecksData data } => (RequiredChecksKnown.Decided, data.Checks.Count(static c => c.Status is not ("pass" or "ticked"))),
        { State: "empty" } => (RequiredChecksKnown.NoneNamed, 0),
        _ => (RequiredChecksKnown.Undecided, 0),
    };
}
