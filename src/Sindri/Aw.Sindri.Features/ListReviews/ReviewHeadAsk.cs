using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.ListReviews;

/// <summary>The PRs whose CI the forge still has to answer, as the last list showed them.</summary>
/// <param name="Pulls">The PRs.</param>
/// <param name="Review">The profile's review block the list was read with, or null.</param>
internal sealed record ReviewHeadAsk(IReadOnlyList<ReviewPull> Pulls, PrReviewSettings? Review);
