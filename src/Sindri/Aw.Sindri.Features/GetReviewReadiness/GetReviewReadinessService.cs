using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Features.GetReviewReadiness;

/// <summary>Joins the strict forge reading and the local records once and decides (issue 5222, PR 2).</summary>
internal sealed class GetReviewReadinessService(IPullRequests pulls, IReadinessPolicySource policy, IReviewReceipts receipts, IProjectProofReader proof, IReadinessDecisions decisions, TimeProvider clock)
    : IService<GetReviewReadinessRequest, GetReviewReadinessResponse>
{
    public ValueTask<Result<GetReviewReadinessResponse>> Handle(GetReviewReadinessRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException(string.Join(' ', "red: readiness service", pulls, policy, receipts, proof, decisions, clock));
}
