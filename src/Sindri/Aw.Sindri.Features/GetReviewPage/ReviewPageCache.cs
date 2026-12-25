using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.GetReviewPage;

/// <summary>
/// The PR page's cache (spec §6.2 "Cache"): the page snapshot per head, and the head's list summary that the Reviews list reads (so a page read refreshes the row it came from).
/// A page whose threads couldn't be read shows those of the cached page of the same head, says when they were read, and doesn't replace that page.
/// When the forge can't be reached the newest cached page answers with an offline note; with none cached the answer is SND-REVIEW-503.
/// </summary>
/// <param name="pages">The page snapshots.</param>
/// <param name="summaries">The per-head summaries.</param>
/// <param name="status">How fresh the views are.</param>
/// <param name="clock">The clock.</param>
/// <param name="findings">The saved review on this machine; it is added to the answer and never cached.</param>
internal sealed class ReviewPageCache(IReviewPages pages, IReviewSummaries summaries, IProjectorStatus status, TimeProvider clock, IReviewFindings? findings = null)
{
    /// <summary>The page with the findings an agent saved for it.</summary>
    /// <returns>The page to show.</returns>
    internal ReviewPageModel WithFindings(ReviewPullRef pull, ReviewPageModel page) => findings?.Read(pull) is { } saved ? page with { Findings = saved } : page;

    /// <summary>Caches the page and its head's list summary, when the caller reads all the docs.</summary>
    /// <returns>The page to show.</returns>
    internal async ValueTask<ReviewPageModel> Save(ReviewPageAsk ask, ReviewPageModel page, ReviewPageFacts facts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(facts);
        var pull = ask.Pull;
        var shown = facts.Threads.Ok ? null : await WithEarlierThreads(pull, page, cancellationToken).ConfigureAwait(false);
        // why: the cache answers the owner, so a page or a summary built from fewer docs must not replace what it holds
        if (!ask.Stored.FullAudience)
        {
            return shown ?? page;
        }

        if (shown is null)
        {
            _ = await pages.Write(pull, page, cancellationToken).ConfigureAwait(false);
        }

        var stored = await summaries.Read(pull, facts.Pr.HeadSha, cancellationToken).ConfigureAwait(false);
        var before = stored.IsSuccess ? stored.Value : null;
        _ = await summaries.Write(pull, KeepFirstSeen(before, Summary(page, facts, before?.RequiredOpen)), cancellationToken).ConfigureAwait(false);
        return shown ?? page;
    }

    // The page with the threads of this head's cached page in its failed panel; null when that page has none that could be read either.
    private async ValueTask<ReviewPageModel?> WithEarlierThreads(ReviewPullRef pull, ReviewPageModel page, CancellationToken cancellationToken)
    {
        var cached = await pages.Read(pull, page.Pr.Head.Sha, cancellationToken).ConfigureAwait(false);
        if (!cached.IsSuccess || cached.Value is not { } hit || hit.Page.Panels.FirstOrDefault(IsConversation) is not { State: not "error" } earlier)
        {
            return null;
        }

        var note = "threads from " + hit.CachedAt.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture) + ", couldn't read them again";
        return page with
        {
            Panels = [.. page.Panels.Select(p => IsConversation(p) ? p with { Data = earlier.Data } : p)],   // why: it stays an error, so nothing marks old threads as fine
            Strip = page.Panels.Any(IsConversation) ? [.. page.Strip, new ReviewPageStrip(earlier.Key, note) { At = hit.CachedAt }] : page.Strip,
        };
    }

    private static bool IsConversation(ReviewPagePanel panel) => string.Equals(panel.Key, "conversation", StringComparison.Ordinal);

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

    // The newest cached page, marked as the one a newer read follows; null when there is none for this caller.
    internal async ValueTask<ReviewPageModel?> Shown(ReviewPageAsk ask, CancellationToken cancellationToken) =>
        await Newest(ask, cancellationToken).ConfigureAwait(false) is { } hit ? Marked(hit, "reading a newer copy") : null;

    private ReviewPageModel Marked(CachedReviewPage hit, string note) =>
        hit.Page with { AsOf = status.Current.AsOf, Offline = new ReviewPageOffline(hit.CachedAt, "as of " + hit.CachedAt.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture) + ", " + note) };

    internal async ValueTask<Result<ReviewPageModel>> Offline(ReviewPageAsk ask, string? refusedCode, CancellationToken cancellationToken)
    {
        var refused = refusedCode is null ? string.Empty
            : string.Equals(refusedCode, SindriErrors.ForgeSsoRequired.Code, StringComparison.Ordinal) ? $". GitHub refused: the organization needs this token authorized for SSO ({refusedCode})"
            : $". GitHub refused: {refusedCode}";
        return await Newest(ask, cancellationToken).ConfigureAwait(false) is { } hit
            ? Marked(hit, "the PR may have moved" + refused)
            : SindriErrors.ReviewOfflineUncached.With("Offline, and this PR isn't cached yet" + refused);
    }

    // why: a cached page names the docs its builder could read, so it answers only a caller who reads all of them; anyone narrower gets a page built from its own read or none
    private async ValueTask<CachedReviewPage?> Newest(ReviewPageAsk ask, CancellationToken cancellationToken)
    {
        if (!ask.Stored.FullAudience)
        {
            return null;
        }

        var cached = await pages.Newest(ask.Pull, cancellationToken).ConfigureAwait(false);
        return cached.IsSuccess ? cached.Value : null;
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
