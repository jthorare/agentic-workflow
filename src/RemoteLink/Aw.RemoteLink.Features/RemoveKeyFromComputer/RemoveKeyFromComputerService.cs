using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.RemoveKeyFromComputer;

internal sealed class RemoveKeyFromComputerService(ComputerLinks links) : IService<RemoveKeyFromComputerRequest, RemoveKeyFromComputerResponse>
{
    public async ValueTask<Result<RemoveKeyFromComputerResponse>> Handle(RemoveKeyFromComputerRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var state = await links.Do(request.ComputerId, static (link, token) => link.RemoveKeyFromComputer(token), cancellationToken).ConfigureAwait(false);
        return state.Map(static s => new RemoveKeyFromComputerResponse(s));
    }
}
