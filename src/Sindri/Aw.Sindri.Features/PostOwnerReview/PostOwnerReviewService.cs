using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.PostOwnerReview;

/// <summary>Posts one review as the owner through the owner's own forge client (PR review page spec §8.3).</summary>
internal sealed class PostOwnerReviewService : IService<PostOwnerReviewRequest, PostOwnerReviewResponse>
{
    internal PostOwnerReviewService(ICallerContextAccessor callers, IReviewFacts facts, IOwnerReviews owner)
    {
        ArgumentNullException.ThrowIfNull(callers);
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(owner);
    }

    public ValueTask<Result<PostOwnerReviewResponse>> Handle(PostOwnerReviewRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
}
