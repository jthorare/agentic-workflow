using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>Names the paired device behind the call. Any caller that is not a paired device gets SND-REMOTE-001.</summary>
/// <param name="store">The devices.</param>
/// <param name="callers">The current caller.</param>
internal sealed class GetRemoteSessionService(IPairedDeviceStore store, ICallerContextAccessor callers) : IService<GetRemoteSessionRequest, RemoteSessionResponse>
{
    public async ValueTask<Result<RemoteSessionResponse>> Handle(GetRemoteSessionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current?.RemoteDevice is not { } id)
        {
            return SindriErrors.RemoteUnauthorized.With("This device isn't paired, or its pairing was revoked (fix: on the host run 'sindri remote pair', then pair this device again)");
        }

        var devices = await store.Devices(cancellationToken).ConfigureAwait(false);
        if (devices.IsError)
        {
            return devices.Error;
        }

        return devices.Value.FirstOrDefault(d => d.Id == id && d.RevokedAt is null) is { } device ? new RemoteSessionResponse(device.Id, device.Name) : SindriErrors.RemoteUnauthorized.With("This device isn't paired, or its pairing was revoked (fix: on the host run 'sindri remote pair', then pair this device again)");
    }
}
