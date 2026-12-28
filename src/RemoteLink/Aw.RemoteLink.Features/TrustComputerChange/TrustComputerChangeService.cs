using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.TrustComputerChange;

internal sealed class TrustComputerChangeService(ComputerLinks links) : IService<TrustComputerChangeRequest, TrustComputerChangeResponse>
{
    public async ValueTask<Result<TrustComputerChangeResponse>> Handle(TrustComputerChangeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var state = await links.Do(request.ComputerId, static (link, token) => link.TrustComputerChange(token), cancellationToken).ConfigureAwait(false);
        return state.Map(static s => new TrustComputerChangeResponse(s));
    }
}
