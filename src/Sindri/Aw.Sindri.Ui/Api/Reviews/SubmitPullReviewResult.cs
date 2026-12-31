namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>Response of POST /sindri/reviews/{owner}/{repo}/{number}/submit.</summary>
/// <param name="Already">True when this review was already delivered, so nothing was sent again.</param>
internal sealed record SubmitPullReviewResult(bool Already);
