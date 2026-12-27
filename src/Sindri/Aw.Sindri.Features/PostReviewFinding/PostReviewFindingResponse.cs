namespace Aw.Sindri.Features.PostReviewFinding;

/// <summary>What a post did.</summary>
/// <param name="Already">True when this finding was on the pull request before, so nothing was sent.</param>
internal sealed record PostReviewFindingResponse(bool Already);
