using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>One read of a pull request for 'pr_wait' (#5511 PR 1): the decision and the facts a caller branches on. Check names are forge text: untrusted.</summary>
/// <param name="Met">True when the wait is over.</param>
/// <param name="Reason">Why it is over (checks_passed, checks_failed, checks_cancelled, merged, closed, changes_requested, conflict, open_threads); empty while it is not.</param>
/// <param name="State">open, closed or merged.</param>
/// <param name="Checks">none, pending, passing or failing, for the head commit.</param>
/// <param name="Failing">The names of the failing checks.</param>
/// <param name="ReviewDecision">APPROVED, CHANGES_REQUESTED or empty.</param>
/// <param name="UnresolvedThreads">How many review threads are open.</param>
/// <param name="HeadSha">The head commit.</param>
public sealed record PrWaitReport(bool Met, string Reason, string State, string Checks, IReadOnlyList<string> Failing, string ReviewDecision, int UnresolvedThreads, string HeadSha)
{
    /// <summary>
    /// Reads a pull request and its review threads once and decides. Two calls: the pull request first, then the threads. So the head, the checks and the state are the older
    /// reading, and the thread count the newer one. A head that moves in between leaves the report on the head the first call saw, whose checks it names. Either call's error is the answer.
    /// </summary>
    /// <param name="pulls">Reads the pull request.</param>
    /// <param name="link">The pull request's link.</param>
    /// <param name="until">One of <see cref="PrWaitCondition.All"/>.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The report, or the error.</returns>
    public static async ValueTask<Result<PrWaitReport>> Read(IPullRequests pulls, string link, string until, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pulls);
        var pull = await pulls.Get(link, cancellationToken).ConfigureAwait(false);
        if (pull.IsError)
        {
            return pull.Error;
        }

        var threads = await pulls.Threads(link, cancellationToken).ConfigureAwait(false);
        return threads.IsError ? threads.Error : Of(pull.Value, threads.Value.Count(static t => t.Kind == PullCommentKind.Thread && !t.Resolved), until);
    }

    /// <summary>Reads the decision off a pull request.</summary>
    /// <param name="pull">The pull request as the forge reports it now.</param>
    /// <param name="openThreads">How many of its review threads are open.</param>
    /// <param name="until">One of <see cref="PrWaitCondition.All"/>.</param>
    /// <returns>The report.</returns>
    public static PrWaitReport Of(PullView pull, int openThreads, string until)
    {
        ArgumentNullException.ThrowIfNull(pull);
        var (met, reason) = PrWaitCondition.Decide(pull, openThreads, until);
        return new PrWaitReport(met, reason, pull.State.ToString().ToLowerInvariant(), pull.Checks.State.ToString().ToLowerInvariant(), pull.Checks.Failing, pull.ReviewDecision ?? string.Empty, openThreads, pull.HeadSha);
    }

    /// <summary>The block's outputs for this read; 'timedOut' is false until the workflow gives up.</summary>
    /// <returns>The outputs by name.</returns>
    public IReadOnlyDictionary<string, JsonNode?> ToOutputs() => new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
    {
        ["met"] = Met,
        ["timedOut"] = false,
        ["reason"] = Reason,
        ["state"] = State,
        ["checks"] = Checks,
        ["failing"] = new JsonArray([.. Failing.Select(static f => (JsonNode?)JsonValue.Create(f))]),
        ["reviewDecision"] = ReviewDecision,
        ["unresolvedThreads"] = UnresolvedThreads,
        ["headSha"] = HeadSha,
    };
}
