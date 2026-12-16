namespace Aw.Meta.Core.Watch;

/// <summary>What a pull request's reviews said at one poll (#4904): GitHub's review decision and the newest submitted review.</summary>
/// <param name="Decision">reviewDecision: CHANGES_REQUESTED, APPROVED, REVIEW_REQUIRED, or empty when the repo needs no review.</param>
/// <param name="Author">The login of the newest review's author; null when there is no submitted review.</param>
/// <param name="State">The newest review's state (COMMENTED, CHANGES_REQUESTED, APPROVED, DISMISSED); null when there is none.</param>
/// <param name="At">When the newest review was submitted; null when there is none. A reply in an inline thread is a review too, so it moves this.</param>
public sealed record PrReview(string Decision, string? Author, string? State, DateTimeOffset? At);
