using Aw.Kernel.Services;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.ListReviews;

/// <summary>The Waiting on you rows of the Reviews list, as the Home collector reads them through <see cref="IWaitingReviews"/>.</summary>
/// <param name="reviews">The Reviews list.</param>
internal sealed class ListReviewsWaiting(IService<ListReviewsRequest, ListReviewsResponse> reviews) : IWaitingReviews
{
    public async ValueTask<IReadOnlyList<ReviewRow>?> Read(CancellationToken cancellationToken)
    {
        var list = await reviews.Handle(new ListReviewsRequest(), cancellationToken).ConfigureAwait(false);
        if (list.IsError || list.Value.Connect is not null || list.Value.Login is null)
        {
            return null;
        }

        return [.. list.Value.Groups
            .Where(static g => g.Kind == ReviewGroupKind.Waiting)
            .SelectMany(static g => g.Sections)
            .SelectMany(static s => s.Rows)
            .Where(static r => r.Waiting is not null)];
    }
}
