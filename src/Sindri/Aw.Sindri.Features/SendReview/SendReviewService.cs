using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.SendReview;

internal sealed class SendReviewService(ICallerContextAccessor callers, IReviewRepos repos, IReviewFacts facts, IPullRequests pulls, ReviewSendGate gate) : IService<SendReviewRequest, SendReviewResponse>
{
    public ValueTask<Result<SendReviewResponse>> Handle(SendReviewRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException($"{callers} {repos} {facts} {pulls} {gate} {request} {cancellationToken}");
}
