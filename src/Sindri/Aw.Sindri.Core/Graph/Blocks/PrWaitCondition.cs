using System.Collections.Frozen;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// What 'pr_wait' waits for (#5511 PR 1), as one pure decision over a pull request's read. A pull request that merged or closed ends every wait, because nothing more will happen on it;
/// 'state' tells the caller which. Checks count only when they ran on the head the pull request has now: right after a push the forge still reports the old head's green.
/// </summary>
public static class PrWaitCondition
{
    // why: the conclusions that say a check ran and went wrong; 'cancelled' is the one red conclusion left out
    private static readonly FrozenSet<string> _failedConclusions = FrozenSet.ToFrozenSet(["failure", "timed_out", "action_required", "startup_failure"], StringComparer.Ordinal);

    /// <summary>The checks on the head passed (the wait also ends early when they finished red: checks_failed, or checks_cancelled when none failed and some were cancelled).</summary>
    public const string ChecksPass = "checks_pass";

    /// <summary>The checks on the head finished, green or red.</summary>
    public const string ChecksDone = "checks_done";

    /// <summary>The pull request merged (a close without a merge also ends the wait).</summary>
    public const string Merged = "merged";

    /// <summary>The pull request closed or merged.</summary>
    public const string Closed = "closed";

    /// <summary>Anything that needs a person or an agent, checked as it stands now (a standing CHANGES_REQUESTED or open thread is met at once, so act on it before waiting again): checks finished red or cancelled, changes requested, a conflict, open review threads, or the pull request ended.</summary>
    public const string Attention = "attention";

    /// <summary>The values 'until' takes.</summary>
    public static IReadOnlyList<string> All { get; } = [ChecksPass, ChecksDone, Merged, Closed, Attention];

    /// <summary>Decides whether the wait is over.</summary>
    /// <param name="pull">The pull request as the forge reports it now.</param>
    /// <param name="openThreads">How many review threads are open.</param>
    /// <param name="until">One of <see cref="All"/>.</param>
    /// <returns>Whether it is over, and the word that says why ('' while it is not).</returns>
    public static (bool Met, string Reason) Decide(PullView pull, int openThreads, string until)
    {
        ArgumentNullException.ThrowIfNull(pull);
        if (pull.State != PullState.Open)
        {
            return (true, pull.State == PullState.Merged ? "merged" : "closed");
        }

        var onHead = string.Equals(pull.Checks.Sha, pull.HeadSha, StringComparison.Ordinal);
        var done = onHead && pull.Checks.State is PullChecksState.Passing or PullChecksState.Failing && pull.Checks.Pending == 0;
        return until switch
        {
            ChecksPass => done ? (true, Finished(pull.Checks)) : (false, string.Empty),   // why: red checks can never turn green on this head, so waiting for green would sit out the whole timeout
            ChecksDone => done ? (true, Finished(pull.Checks)) : (false, string.Empty),
            Attention => Attending(pull, openThreads, done),
            _ => (false, string.Empty),   // 'merged' and 'closed' wait on the state alone
        };
    }

    // why: a cancelled check ran nothing to the end (no free runner, a superseded run), so it is rerun, never read as a failed test; one real failure beside it is still checks_failed
    private static string Finished(PullChecks checks)
    {
        if (checks.State == PullChecksState.Passing)
        {
            return "checks_passed";
        }

        var runs = checks.Runs ?? [];
        return runs.Any(static r => string.Equals(r.Conclusion, "cancelled", StringComparison.Ordinal)) && !runs.Any(static r => _failedConclusions.Contains(r.Conclusion))
            ? "checks_cancelled"
            : "checks_failed";
    }

    private static (bool Met, string Reason) Attending(PullView pull, int openThreads, bool done)
    {
        if (done && pull.Checks.State == PullChecksState.Failing)
        {
            return (true, Finished(pull.Checks));
        }

        if (string.Equals(pull.ReviewDecision, "CHANGES_REQUESTED", StringComparison.OrdinalIgnoreCase))
        {
            return (true, "changes_requested");
        }

        if (pull.Mergeable == false)
        {
            return (true, "conflict");
        }

        return openThreads > 0 ? (true, "open_threads") : (false, string.Empty);
    }
}
