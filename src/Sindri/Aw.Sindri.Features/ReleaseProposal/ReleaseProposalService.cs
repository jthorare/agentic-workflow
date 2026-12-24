using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Evolve;

namespace Aw.Sindri.Features.ReleaseProposal;

/// <summary>Releases a held proposal. The owner's call: an agent session is refused (SND-AUTH-002), so no agent un-parks its own proposals.</summary>
/// <param name="store">The proposals.</param>
/// <param name="callers">The current caller.</param>
internal sealed class ReleaseProposalService(IProposalStore store, ICallerContextAccessor callers) : IService<ReleaseProposalRequest, ReleaseProposalResponse>
{
    public async ValueTask<Result<ReleaseProposalResponse>> Handle(ReleaseProposalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { Class: CallerClass.Human or CallerClass.Session or CallerClass.Service } caller)
        {
            return SindriErrors.AuthRefused.With("Releasing a proposal is the owner's to do; a session can't (fix: ask the owner to run 'sindri proposal release')");
        }

        var released = await store.Release(request.Id, caller.Actor, cancellationToken).ConfigureAwait(false);
        return released.IsError ? released.Error : new ReleaseProposalResponse(ProposalSummary.From(released.Value));
    }
}
