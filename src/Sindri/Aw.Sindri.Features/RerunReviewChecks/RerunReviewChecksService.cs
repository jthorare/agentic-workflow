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
    public async ValueTask<Result<RerunReviewChecksResponse>> Handle(RerunReviewChecksRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessOwner(callers, "running checks again") is { } refusal)
        {
            return refusal;
        }

        var link = await ReviewPullLink.Find(repos, facts, $"{request.Owner}/{request.Repo}", request.Number, cancellationToken).ConfigureAwait(false);
        if (link.IsError)
        {
            return link.Error;
        }

        var pull = await pulls.Get(link.Value, cancellationToken).ConfigureAwait(false);
        if (pull.IsError)
        {
            return pull.Error;
        }

        if (!string.Equals(pull.Value.HeadSha, request.Head, StringComparison.OrdinalIgnoreCase))
        {
            return new RerunReviewChecksResponse("moved");
        }

        var ran = await gate.Once(link.Value + " " + request.Head, () => pulls.RerunChecks(link.Value, request.Head, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (ran.IsError)
        {
            return ran.Error;
        }

        return ReferenceEquals(ran.Value, RerunGate.Recently) ? new RerunReviewChecksResponse("recent") : Answer(ran.Value);
    }

    private static RerunReviewChecksResponse Answer(PullRerun ran)
    {
        var outcome = ran switch
        {
            { Accepted: 0, StillRunning: true } => "running",
            { Accepted: 0 } => "nothing",
            _ when ran.Accepted >= ran.Asked => "rerun",
            { StillRunning: true } => "partial-running",
            _ => "partial",
        };
        return new RerunReviewChecksResponse(outcome, ran.Asked, ran.Accepted, ran.Refusal);
    }
}
