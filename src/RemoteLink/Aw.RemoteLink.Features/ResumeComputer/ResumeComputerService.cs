using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.ResumeComputer;

internal sealed class ResumeComputerService(ComputerLinks links) : IService<ResumeComputerRequest, ResumeComputerResponse>
{
    public async ValueTask<Result<ResumeComputerResponse>> Handle(ResumeComputerRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var state = await links.Do(request.ComputerId, static (link, _) => ValueTask.FromResult<Result<LinkState>>(link.Resume()), cancellationToken).ConfigureAwait(false);
        return state.Map(static s => new ResumeComputerResponse(s));
    }
}
