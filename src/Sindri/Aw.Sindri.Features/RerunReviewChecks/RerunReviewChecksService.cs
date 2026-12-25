using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.RerunReviewChecks;

/// <summary>Asks GitHub to run a PR's failed checks again (issue 3099). Only the person at the keyboard may, and only for the head that person sees.</summary>
/// <param name="callers">The caller.</param>
/// <param name="repos">The synced repos.</param>
/// <param name="facts">The stored PR records.</param>
/// <param name="pulls">The forge port.</param>
/// <param name="gate">Keeps two presses at one run.</param>
internal sealed class RerunReviewChecksService(ICallerContextAccessor callers, IReviewRepos repos, IReviewFacts facts, IPullRequests pulls, RerunGate gate) : IService<RerunReviewChecksRequest, RerunReviewChecksResponse>
{
    public ValueTask<Result<RerunReviewChecksResponse>> Handle(RerunReviewChecksRequest request, CancellationToken cancellationToken)
    {
        _ = (callers, repos, facts, pulls, gate);
        throw new NotSupportedException();
    }
}
