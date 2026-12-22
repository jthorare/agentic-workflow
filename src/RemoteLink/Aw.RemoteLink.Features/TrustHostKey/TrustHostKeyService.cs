using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.TrustHostKey;

internal sealed class TrustHostKeyService(ComputerLinks links) : IService<TrustHostKeyRequest, TrustHostKeyResponse>
{
    public async ValueTask<Result<TrustHostKeyResponse>> Handle(TrustHostKeyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var state = await links.Do(request.ComputerId, static (link, token) => link.TrustHostKey(token), cancellationToken).ConfigureAwait(false);
        return state.Map(static s => new TrustHostKeyResponse(s));
    }
}
