using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.ListReviews;

/// <summary>
/// The per-head summary behind a row's CI and open required checks (PR review page spec §6.1, §6.2 "Cache"), read by serve's background loop and never while the list is answered (#5996). A head with a stored summary costs nothing; one without is read from the forge
/// (<see cref="IPullRequests.Get"/> for the check runs, <see cref="IPullRequests.Files"/> for the changed paths), at most <see cref="MaxHeadsAtOnce"/> at a time, decided and stored. A forge failure
/// stops reading new heads for this call (a rate limit, a rejected credential or an unreachable forge), except a PR the forge doesn't have, which skips only itself, and a repo the forge refuses (SND-FORGE-005), which skips that repo's PRs; a stored summary whose CI is still running is read again;
/// when a body: or manual: check applies after the <c language="text">when</c> globs, only the PR page can decide (the list has no PR body and no ticks), so the summary is undecided and keeps the head's stored count while CI still runs, or none (#5067); a stored summary with no known state (written before #5067) is read again;
/// each row then keeps its newest stored summary, even of an older head, or none.
/// </summary>
/// <param name="cache">The stored summaries.</param>
/// <param name="forge">The forge port.</param>
/// <param name="clock">The clock.</param>
/// <param name="logger">Warns once per repo per call when the forge refuses a repo, so a token without pull request access shows up somewhere.</param>
internal sealed partial class ReviewSummaryReader(IReviewSummaries cache, IPullRequests forge, TimeProvider clock, ILogger<ReviewSummaryReader> logger)
{
    /// <summary>The most heads read from the forge at once.</summary>
    internal const int MaxHeadsAtOnce = 4;

    /// <summary>Reads or builds the summary of each PR.</summary>
    /// <param name="pulls">The PRs the list shows.</param>
    /// <param name="review">The approved profile's review block, or null.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The summary by repo and number; a PR with none is left out.</returns>
    internal Task<IReadOnlyDictionary<(string Repo, int Number), ReviewSummary>> Read(IReadOnlyList<ReviewPull> pulls, PrReviewSettings? review, CancellationToken cancellationToken) =>
        Read(pulls, review, static () => { }, reads: null, cancellationToken);

    /// <summary>Reads or builds the summary of each PR, and says which writes changed something.</summary>
    /// <param name="pulls">The PRs the list shows.</param>
    /// <param name="review">The approved profile's review block, or null.</param>
    /// <param name="changed">Called after each stored summary or repo refusal state that differs from before, from any thread.</param>
    /// <param name="reads">Records refused repos (SND-FORGE-005) and clears them once a forge read succeeds, or null.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The summary by repo and number; a PR with none is left out.</returns>
    internal async Task<IReadOnlyDictionary<(string Repo, int Number), ReviewSummary>> Read(IReadOnlyList<ReviewPull> pulls, PrReviewSettings? review, Action changed, ReviewHeadReads? reads, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pulls);
        ConcurrentDictionary<(string Repo, int Number), ReviewSummary> found = new();
        var pass = new Pass(review, changed, reads);
        await Parallel.ForEachAsync(pulls, new ParallelOptions { MaxDegreeOfParallelism = MaxHeadsAtOnce, CancellationToken = cancellationToken }, async (pull, ct) =>
        {
            if (ReviewPullRef.TryParse(pull.Repo, pull.Number) is not { } reference)
            {
                return;
            }

            var summary = pull.HeadSha is { } head && ReviewPullRef.IsSha(head) ? await ForHead(pull, reference, head, pass, ct).ConfigureAwait(false) : null;
            summary ??= await Newest(reference, ct).ConfigureAwait(false);
            if (summary is not null)
            {
                found[(pull.Repo, pull.Number)] = summary;
            }
        }).ConfigureAwait(false);
        return found;
    }

    private async ValueTask<ReviewSummary?> Newest(ReviewPullRef reference, CancellationToken cancellationToken)
    {
        var newest = await cache.Newest(reference, cancellationToken).ConfigureAwait(false);
        return newest.IsError ? null : newest.Value;
    }

    private async ValueTask<ReviewSummary?> ForHead(ReviewPull pull, ReviewPullRef reference, string head, Pass pass, CancellationToken cancellationToken)
    {
        var stored = await Stored(reference, head, cancellationToken).ConfigureAwait(false);
        if (Settled(stored) is { } hit)
        {
            return hit;
        }

        if (!pass.MayRead(pull.Repo) || pull.Url is not { } link)
        {
            return null;
        }

        var view = await forge.Get(link, cancellationToken).ConfigureAwait(false);
        if (view.IsError)
        {
            return Failed(pass, view.Error, pull.Repo);
        }

        // why: the stored record's head can lag the forge's; the summary is saved under the forge's head, so look there before reading the files
        (stored, var current) = await AtForgeHead(reference, head, view.Value.HeadSha, stored, cancellationToken).ConfigureAwait(false);
        if (current is not null)
        {
            pass.Succeeded(pull.Repo);
            return current;
        }

        var files = await forge.Files(link, cancellationToken).ConfigureAwait(false);
        if (files.IsError)
        {
            return Failed(pass, files.Error, pull.Repo);
        }

        // why: a running head is decided again; when the list can't decide, the count the page stored for this head stays only while CI still runs (#5067)
        var summary = Decide(pull, view.Value, files.Value, pass.Review, stored?.RequiredOpen);
        await Save(reference, summary, stored, pass, cancellationToken).ConfigureAwait(false);
        return summary;
    }

    private async ValueTask<(ReviewSummary? Stored, ReviewSummary? Hit)> AtForgeHead(ReviewPullRef reference, string head, string forgeHead, ReviewSummary? stored, CancellationToken cancellationToken)
    {
        if (string.Equals(forgeHead, head, StringComparison.OrdinalIgnoreCase))
        {
            return (stored, null);
        }

        var moved = await Stored(reference, forgeHead, cancellationToken).ConfigureAwait(false);
        return (moved, Settled(moved));
    }

    private async ValueTask Save(ReviewPullRef reference, ReviewSummary summary, ReviewSummary? stored, Pass pass, CancellationToken cancellationToken)
    {
        var written = await cache.Write(reference, summary, cancellationToken).ConfigureAwait(false);
        var differs = written.IsSuccess && stored != summary with { At = stored?.At ?? summary.At };   // the time alone changes at each read of running CI
        pass.Succeeded($"{reference.Owner}/{reference.Repo}", differs);
    }

    // why: logs once per refused repo per pass; ReviewHeadReads carries the refusal to the list (#3132)
    private ReviewSummary? Failed(Pass pass, Error error, string repo)
    {
        if (pass.Failed(error, repo))
        {
            LogRepoRefused(logger, repo, error.Message);
        }

        return null;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "SND-FORGE-005 the forge refused {Repo}; its PRs show no CI this pass: {Detail}")]
    private static partial void LogRepoRefused(ILogger logger, string repo, string detail);

    private async ValueTask<ReviewSummary?> Stored(ReviewPullRef reference, string head, CancellationToken cancellationToken)
    {
        var stored = await cache.Read(reference, head, cancellationToken).ConfigureAwait(false);
        return stored.IsSuccess ? stored.Value : null;
    }

    // why: a summary taken while CI was still running would show "running" until the next push, so only a finished one is a hit;
    // one stored before #5067 has no known state and may say "no required checks" for a manual or body check, so it is decided once more
    internal static ReviewSummary? Settled(ReviewSummary? stored) => stored is { Ci: not ReviewCi.Running, Known: not null } ? stored : null;

    private static IReadOnlyList<PrReviewCheck> Checks(PrReviewSettings? review, string repo)
    {
        var settings = PrReviewDefaults.For(review, repo).Settings ?? PrReviewDefaults.Resolve(review, PrReviewDefaults.DefaultName);
        return settings?.Checks ?? [];
    }

    // why: the page owns the body: and manual: checks (the list has no PR body and no ticks); one that applies leaves the list undecided rather than counted or "no required checks" (#5067)
    private static bool PageOnly(RequiredCheckResult result) => string.Equals(result.Need, "body", StringComparison.Ordinal) || string.Equals(result.Need, "manual", StringComparison.Ordinal);

    private ReviewSummary Decide(ReviewPull pull, PullView view, PullFiles files, PrReviewSettings? review, int? kept)
    {
        var checks = Checks(review, pull.Repo);
        var runs = view.Checks.Runs ?? [];
        var inputs = new RequiredCheckInputs(
            checks, [.. files.Files.Select(static f => f.Path)], view.HeadSha, runs, Body: null, new HashSet<string>(StringComparer.Ordinal),
            pull.Claims.Count > 0 ? [.. pull.Claims.Select(static c => c.Ref)] : null, reference => pull.Claims.Any(c => c.Resolved && string.Equals(c.Ref, reference, StringComparison.Ordinal)));
        var ci = view.Checks.Runs is null ? FromState(view.Checks.State) : RequiredChecks.RollUp(runs, view.HeadSha);
        // why: the page calls it "no required checks" after the when globs drop checks, so the list decides on the same results or the row flips on page open (#5066); a page-only check the globs drop doesn't count
        var results = RequiredChecks.Evaluate(inputs);
        var (known, open) = results.Count == 0 ? (RequiredChecksKnown.NoneNamed, 0)
            : results.Any(PageOnly) ? (RequiredChecksKnown.Undecided, 0)
            : (RequiredChecksKnown.Decided, RequiredChecks.OpenCount(results));
        // why: the page's count was taken while CI ran and counts the running CI checks open; once CI settles it is stale, so the row says notRead until the page reads again (#5067)
        var keep = ci == ReviewCi.Running ? kept : null;
        return new ReviewSummary(view.HeadSha, ci, ReviewSummary.RequiredOpenFor(known, open, keep), clock.GetUtcNow(), ci == ReviewCi.Fail ? RequiredChecks.OldestFailure(runs, view.HeadSha) : null, known);
    }

    private static ReviewCi FromState(PullChecksState state) => state switch
    {
        PullChecksState.Passing => ReviewCi.Pass,
        PullChecksState.Failing => ReviewCi.Fail,
        PullChecksState.Pending => ReviewCi.Running,
        PullChecksState.None => ReviewCi.None,
        _ => ReviewCi.None,
    };

    // why: one forge failure stops every later head read of the same call, whichever worker saw it
    private sealed class Pass(PrReviewSettings? review, Action changed, ReviewHeadReads? reads)
    {
        private readonly ConcurrentDictionary<string, bool> _refusedRepos = new(StringComparer.OrdinalIgnoreCase);
        private int _stopped;

        internal PrReviewSettings? Review { get; } = review;

        internal Action Changed { get; } = changed;

        internal bool MayRead(string repo) => Volatile.Read(ref _stopped) == 0 && !_refusedRepos.ContainsKey(repo);

        // why: one change per PR, whether it is the stored summary, the repo that answers again, or both
        internal void Succeeded(string repo, bool stored = false)
        {
            if (reads?.ClearRefused(repo) == true || stored)
            {
                Changed();
            }
        }

        // why: a missing PR is only that PR's problem; a repo the forge turns away is only that repo's; a bad credential, a rate limit or an unreachable forge would hit every later PR too
        // returns true only for the first refusal of a repo in this pass
        internal bool Failed(Error error, string repo)
        {
            // SSO (SND-FORGE-006) is the repo's organization turning the token away: the same reach as a repo refusal
            if (error.Code == SindriErrors.ForgeRepoRefused.Code || error.Code == SindriErrors.ForgeSsoRequired.Code)
            {
                if (reads?.MarkRefused(repo) == true)
                {
                    Changed();
                }

                return _refusedRepos.TryAdd(repo, value: true);
            }

            if (error.Kind != ErrorKind.NotFound)
            {
                Volatile.Write(ref _stopped, 1);
            }

            return false;
        }
    }
}
