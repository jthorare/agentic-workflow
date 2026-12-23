using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.SuspendComputer;

internal sealed class SuspendComputerService(ComputerLinks links) : IService<SuspendComputerRequest, SuspendComputerResponse>
{
    public async ValueTask<Result<SuspendComputerResponse>> Handle(SuspendComputerRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var state = await links.Do(request.ComputerId, static (link, _) => ValueTask.FromResult<Result<LinkState>>(link.Suspend()), cancellationToken).ConfigureAwait(false);
        return state.Map(static s => new SuspendComputerResponse(s));
    }
}
