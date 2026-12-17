using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Core.Reviews.Recheck;

namespace Aw.Sindri.Features.GetReviewReadiness;

/// <summary>
/// Joins the strict forge reading and the local records once and decides (issue 5222, PR 2). It only reads from the forge: the
/// strict reading and the changed files. A forge that reads nothing is an error; every other missing input is a hold. The
/// decision is appended to the private record once per input digest; a decision that can't be recorded is returned as a hold.
/// </summary>
internal sealed class GetReviewReadinessService(IPullRequests pulls, IReadinessPolicySource policy, IReviewReceipts receipts, IProjectProofReader proof, IReadinessDecisions decisions, TimeProvider clock, IRecheckGate? gate = null)
    : IService<GetReviewReadinessRequest, GetReviewReadinessResponse>
{
    public async ValueTask<Result<GetReviewReadinessResponse>> Handle(GetReviewReadinessRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Guard is not null)
        {
            throw new NotSupportedException($"red: record a fenced read through {gate}");
        }

        var observed = await pulls.Observe(request.Link, cancellationToken).ConfigureAwait(false);
        if (observed.IsError)
        {
            return observed.Error;
        }

        var pull = observed.Value;
        var files = await pulls.Files(request.Link, cancellationToken).ConfigureAwait(false);
        var diff = files.IsSuccess ? PullDiff.Digest(files.Value) : null;
        var target = pull.Target;
        var inputs = new ReadinessInputs(
            await policy.Read(cancellationToken).ConfigureAwait(false),
            pull,
            diff,
            await receipts.Newest(target.RepoId, target.Number, cancellationToken).ConfigureAwait(false),
            await Proof(target, diff, cancellationToken).ConfigureAwait(false),
            clock.GetUtcNow());
        var decision = ReviewReadiness.Decide(inputs);
        var recorded = await decisions.Append(decision, cancellationToken).ConfigureAwait(false);
        return recorded.IsSuccess
            ? new GetReviewReadinessResponse(decision, recorded.Value)
            : new GetReviewReadinessResponse(Unrecorded(decision, recorded.Error), Recorded: false);
    }

    // why: a null merge base or diff never reaches the proof reader as a stand-in string; the proof is not read and holds
    private async ValueTask<Result<ProjectProof>> Proof(ObservedPullTarget target, string? diff, CancellationToken cancellationToken) =>
        target.MergeBase is { } mergeBase && diff is not null
            ? await proof.Read(new ProjectProofRequest(target.RepoId, target.Number, target.BaseTip, mergeBase, target.Head, diff), cancellationToken).ConfigureAwait(false)
            : SindriErrors.ReadyProofNotRead.With(target.MergeBase is null ? "the merge base is unreadable" : "the diff is unreadable");

    private static ReadinessDecision Unrecorded(ReadinessDecision decision, Error error)
    {
        var holds = decision.Holds.Append(ReadinessHolds.For("DECISION-UNRECORDED", error.Code)).OrderBy(h => h.Code, StringComparer.Ordinal).ToList();
        return decision with { Ready = false, Holds = holds };
    }
}
