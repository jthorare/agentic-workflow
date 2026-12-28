namespace Aw.Sindri.Features.PostReviewFinding;

/// <summary>What a post did.</summary>
/// <param name="Already">True when this finding was on the pull request before, so nothing was sent.</param>
/// <param name="Unsure">True when the forge did not answer, so the comment may or may not be there.</param>
internal sealed record PostReviewFindingResponse(bool Already, bool Unsure = false);
