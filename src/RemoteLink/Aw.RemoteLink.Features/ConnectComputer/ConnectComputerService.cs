using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.ConnectComputer;

internal sealed class ConnectComputerService(ComputerLinks links) : IService<ConnectComputerRequest, ConnectComputerResponse>
{
    public async ValueTask<Result<ConnectComputerResponse>> Handle(ConnectComputerRequest request, CancellationToken cancellationToken)
    {
        var link = links.For(request.Computer);
        if (link.IsError)
        {
            return link.Error;
        }

        var state = await link.Value.Connect(cancellationToken).ConfigureAwait(false);
        return state.Map(static s => new ConnectComputerResponse(s));
    }
}
