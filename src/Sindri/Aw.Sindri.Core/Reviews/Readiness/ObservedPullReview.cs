namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>One submitted review.</summary>
/// <param name="ReviewKey">The review's immutable forge id.</param>
/// <param name="State">APPROVED, CHANGES_REQUESTED, COMMENTED, DISMISSED or PENDING.</param>
/// <param name="Commit">The commit it was submitted on, or null.</param>
/// <param name="Author">Who submitted it.</param>
/// <param name="SubmittedAt">When, or null.</param>
/// <param name="Body">Its untrusted text.</param>
/// <param name="BodyDigest">sha256 of the body.</param>
/// <param name="Url">Its link, or null.</param>
public sealed record ObservedPullReview(long ReviewKey, string State, string? Commit, ObservedPullActor Author, DateTimeOffset? SubmittedAt, string Body, string BodyDigest, string? Url)
{
    /// <summary>Whether the forge says the author can write to the repository; false when it could not say.</summary>
    public bool CanWrite { get; init; }
}
