namespace Aw.Sindri.Features.PostOwnerReview;

/// <summary>How a posted review ended.</summary>
/// <param name="Outcome">posted, or alreadyDelivered for a retry with the same key.</param>
/// <param name="Marker">The marker the review carries: owner-review:&lt;key&gt;.</param>
public sealed record PostOwnerReviewResponse(string Outcome, string Marker);
