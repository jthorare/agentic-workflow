using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>
/// Revokes a device: commit 'revoked_at' first, then cancel the device's registered connections (R5-03; model specs/tla/RemotePairing). A connection registers
/// before it re-reads 'revoked_at', so whichever comes first, the connection ends. A device revoked already is cancelled again: the call is safe to repeat.
/// </summary>
/// <param name="store">The devices.</param>
/// <param name="connections">The open remote connections.</param>
/// <param name="callers">The current caller.</param>
internal sealed class RevokeDeviceService(IPairedDeviceStore store, RemoteConnections connections, ICallerContextAccessor callers) : IService<RevokeDeviceRequest, RevokeDeviceResponse>
{
    public async ValueTask<Result<RevokeDeviceResponse>> Handle(RevokeDeviceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessKeyboard(callers, "Revoking a device") is { } refused)
        {
            return refused;
        }

        var revoked = await store.Revoke(request.Id, callers.Current?.Actor ?? "none", cancellationToken).ConfigureAwait(false);
        return revoked.IsError ? revoked.Error : new RevokeDeviceResponse(RemoteDeviceView.From(revoked.Value), connections.Cancel(request.Id));
    }
}
