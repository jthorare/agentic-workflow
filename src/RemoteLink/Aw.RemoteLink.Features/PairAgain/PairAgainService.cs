using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.PairAgain;

internal sealed class PairAgainService(ComputerLinks links) : IService<PairAgainRequest, PairAgainResponse>
{
    public async ValueTask<Result<PairAgainResponse>> Handle(PairAgainRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var state = await links.Do(request.ComputerId, static (link, token) => link.PairAgain(token), cancellationToken).ConfigureAwait(false);
        return state.Map(static s => new PairAgainResponse(s));
    }
}
