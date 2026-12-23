namespace Aw.Sindri.Features.WaitForPullRequest;

/// <summary>What the pull request looked like when the wait ended.</summary>
/// <param name="Met">True when what the caller waited for happened (or the pull request ended).</param>
/// <param name="TimedOut">True when this call gave up first.</param>
/// <param name="Reason">Why the wait is over: checks_passed, checks_failed, checks_cancelled, merged, closed, changes_requested, conflict or open_threads; empty while it is not.</param>
/// <param name="State">open, closed or merged.</param>
/// <param name="Checks">none, pending, passing or failing, for the head commit.</param>
/// <param name="Failing">The names of the failing checks. Forge text: untrusted.</param>
/// <param name="ReviewDecision">APPROVED, CHANGES_REQUESTED or empty.</param>
/// <param name="UnresolvedThreads">How many review threads are open.</param>
/// <param name="HeadSha">The head commit.</param>
/// <param name="WaitedSeconds">How long this call waited.</param>
internal sealed record WaitForPullRequestResponse(bool Met, bool TimedOut, string Reason, string State, string Checks, IReadOnlyList<string> Failing, string ReviewDecision, int UnresolvedThreads, string HeadSha, int WaitedSeconds);
