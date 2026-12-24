namespace Aw.Forge.Core.Pulls;

/// <summary>
/// One strict, read-only reading of a pull request for a readiness decision (issue 5222, PR 1). Unlike <see cref="PullSnapshot"/>
/// and <see cref="ForgeThread"/>, which serve display, it says whether the read was complete: every page of every list read,
/// the target unchanged from the first request to the last, the required-check policy known. A reading with any gap is not
/// complete, and nothing may treat it as a pass. Bodies are untrusted text, kept for local classification only.
/// </summary>
/// <param name="Target">What was read: the repository, the pull request and the commits it was pinned to.</param>
/// <param name="ObservedAt">When the reading finished.</param>
/// <param name="Gaps">Why the reading is incomplete, in the order they were found; empty when complete.</param>
/// <param name="RetryAfter">How long the forge asked to wait when it throttled the reading, or null.</param>
/// <param name="Counts">How many pages and items each source gave.</param>
/// <param name="Threads">The inline review threads, by root comment, oldest first.</param>
/// <param name="Reviews">The submitted reviews, oldest first, dismissed ones included.</param>
/// <param name="Comments">The conversation comments, oldest first.</param>
/// <param name="Checks">The check runs and commit statuses on the pinned head.</param>
/// <param name="Required">The checks the base branch's policy requires, or why the policy is unknown.</param>
/// <param name="Digest">A sha256 over the target and every item read, so a later reading with the same digest saw the same state.</param>
public sealed record PullObservation(
    ObservedTarget Target,
    DateTimeOffset ObservedAt,
    IReadOnlyList<ObservationGap> Gaps,
    TimeSpan? RetryAfter,
    ObservationCounts Counts,
    IReadOnlyList<ObservedThread> Threads,
    IReadOnlyList<ObservedReview> Reviews,
    IReadOnlyList<ObservedComment> Comments,
    IReadOnlyList<ObservedCheck> Checks,
    RequiredChecks Required,
    string Digest)
{
    /// <summary>Whether the reading had no gap. Only a complete reading can support a decision.</summary>
    public bool Complete => Gaps.Count == 0;
}
