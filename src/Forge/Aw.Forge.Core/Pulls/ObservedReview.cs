namespace Aw.Forge.Core.Pulls;

/// <summary>One submitted review, as the forge recorded it.</summary>
/// <param name="Id">The review's immutable id.</param>
/// <param name="State">The forge's state: APPROVED, CHANGES_REQUESTED, COMMENTED, DISMISSED or PENDING.</param>
/// <param name="Commit">The commit the review was submitted on, or null when the forge gave none.</param>
/// <param name="Author">Who submitted it.</param>
/// <param name="SubmittedAt">When it was submitted, or null.</param>
/// <param name="Body">Its text: untrusted, for local classification only.</param>
/// <param name="BodyDigest">sha256 of the body.</param>
/// <param name="Url">Its link.</param>
public sealed record ObservedReview(
    long Id,
    string State,
    string? Commit,
    ObservedActor Author,
    DateTimeOffset? SubmittedAt,
    string Body,
    string BodyDigest,
    string? Url)
{
    /// <summary>Whether the forge says the author can write to the repository; false when it could not say.</summary>
    public bool CanWrite { get; init; }
}
