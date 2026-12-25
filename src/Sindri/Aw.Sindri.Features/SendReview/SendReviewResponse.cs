namespace Aw.Sindri.Features.SendReview;

/// <summary>How a send ended.</summary>
/// <param name="Outcome">sent; already-sent (this press was posted before); moved (the PR has another head, nothing was sent); line-refused (GitHub refused a line, nothing was sent).</param>
public sealed record SendReviewResponse(string Outcome);
