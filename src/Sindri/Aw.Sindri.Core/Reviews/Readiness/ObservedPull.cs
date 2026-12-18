namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>
/// Sindri's view of the forge's strict reading of a pull request (issue 5222, PR 1's PullObservation). Core never sees a forge
/// type; the Host maps the reading into this. Bodies are untrusted text, kept for local classification only.
/// </summary>
/// <param name="Target">What was read.</param>
/// <param name="Complete">Whether the reading had no gap.</param>
/// <param name="Gaps">Why it is incomplete; empty when complete.</param>
/// <param name="UnresolvedThreads">The root comment ids of the unresolved review threads.</param>
/// <param name="Reviews">The submitted reviews, oldest first.</param>
/// <param name="Comments">The conversation comments, oldest first.</param>
/// <param name="Checks">The checks on the pinned head.</param>
/// <param name="Required">The required-check policy of the base branch.</param>
/// <param name="Digest">The reading's sha256.</param>
public sealed record ObservedPull(
    ObservedPullTarget Target,
    bool Complete,
    IReadOnlyList<ObservedPullGap> Gaps,
    IReadOnlyList<long> UnresolvedThreads,
    IReadOnlyList<ObservedPullReview> Reviews,
    IReadOnlyList<ObservedPullComment> Comments,
    IReadOnlyList<ObservedPullCheck> Checks,
    ObservedPullPolicy Required,
    string Digest);
