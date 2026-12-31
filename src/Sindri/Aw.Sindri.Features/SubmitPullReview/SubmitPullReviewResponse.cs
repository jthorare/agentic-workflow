namespace Aw.Sindri.Features.SubmitPullReview;

/// <summary>What a pull request review submission did.</summary>
/// <param name="Already">True when this review marker was already delivered, so nothing was sent again.</param>
internal sealed record SubmitPullReviewResponse(bool Already);
