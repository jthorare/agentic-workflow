using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Evolve;

namespace Aw.Sindri.Features.RejectProposal;

/// <summary>Rejects a proposal. A person or an agent session may call it.</summary>
/// <param name="store">The proposals.</param>
/// <param name="callers">The current caller.</param>
internal sealed class RejectProposalService(IProposalStore store, ICallerContextAccessor callers) : IService<RejectProposalRequest, RejectProposalResponse>
{
    public async ValueTask<Result<RejectProposalResponse>> Handle(RejectProposalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current?.Class is not (CallerClass.Human or CallerClass.Session or CallerClass.Service))
        {
            return SindriErrors.AuthRefused.With("Rejecting a proposal is for a person or an agent session");
        }

        var rejected = await store.Reject(request.Id, cancellationToken).ConfigureAwait(false);
        return rejected.IsError ? rejected.Error : new RejectProposalResponse(ProposalSummary.From(rejected.Value));
    }
}
