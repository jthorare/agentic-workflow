using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.DisconnectComputer;

internal sealed class DisconnectComputerService(ComputerLinks links) : IService<DisconnectComputerRequest, DisconnectComputerResponse>
{
    public async ValueTask<Result<DisconnectComputerResponse>> Handle(DisconnectComputerRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var state = await links.Do(request.ComputerId, static (link, token) => link.Disconnect(token), cancellationToken).ConfigureAwait(false);
        return state.Map(static s => new DisconnectComputerResponse(s));
    }
}
