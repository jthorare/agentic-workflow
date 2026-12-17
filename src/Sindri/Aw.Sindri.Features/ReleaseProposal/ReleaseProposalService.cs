using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Evolve;

namespace Aw.Sindri.Features.ReleaseProposal;

/// <summary>Releases a held proposal. The owner's call: an agent session is refused (SND-AUTH-002), so no agent un-parks its own proposals.</summary>
/// <param name="store">The proposals.</param>
/// <param name="callers">The current caller.</param>
internal sealed class ReleaseProposalService(IProposalStore store, ICallerContextAccessor callers) : IService<ReleaseProposalRequest, ReleaseProposalResponse>
{
    public ValueTask<Result<ReleaseProposalResponse>> Handle(ReleaseProposalRequest request, CancellationToken cancellationToken)
    {
        _ = (store, callers);   // red: the service is written in the next commit
        throw new NotSupportedException();
    }
}
