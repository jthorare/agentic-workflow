using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.StartSindri;

internal sealed class StartSindriService(ComputerLinks links) : IService<StartSindriRequest, StartSindriResponse>
{
    public async ValueTask<Result<StartSindriResponse>> Handle(StartSindriRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var state = await links.Do(request.ComputerId, static (link, token) => link.StartSindri(token), cancellationToken).ConfigureAwait(false);
        return state.Map(static s => new StartSindriResponse(s));
    }
}
