using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.InstallKey;

internal sealed class InstallKeyService(ComputerLinks links) : IService<InstallKeyRequest, InstallKeyResponse>
{
    public async ValueTask<Result<InstallKeyResponse>> Handle(InstallKeyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var state = await links.Do(request.ComputerId, (link, token) => link.InstallKey(request.Password, token), cancellationToken).ConfigureAwait(false);
        return state.Map(static s => new InstallKeyResponse(s));
    }
}
