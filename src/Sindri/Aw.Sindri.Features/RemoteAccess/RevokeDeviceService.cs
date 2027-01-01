using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>
/// Revokes a device: commit 'revoked_at' first, then cancel the device's registered connections (R5-03; model specs/tla/RemotePairing). A connection registers
/// before it re-reads 'revoked_at', so whichever comes first, the connection ends. A device revoked already is cancelled again: the call is safe to repeat.
/// </summary>
/// <param name="store">The devices.</param>
/// <param name="connections">The open remote connections.</param>
/// <param name="callers">The current caller.</param>
/// <param name="sends">Drops what is kept about the device's address.</param>
internal sealed class RevokeDeviceService(IPairedDeviceStore store, RemoteConnections connections, ICallerContextAccessor callers, IPhoneSends sends)
    : IService<RevokeDeviceRequest, RevokeDeviceResponse>
{
    public async ValueTask<Result<RevokeDeviceResponse>> Handle(RevokeDeviceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.Refusal(callers, "Revoking a device") is { } refused)
        {
            return refused;
        }

        var revoked = await store.Revoke(request.Id, callers.Current?.Actor ?? "none", cancellationToken).ConfigureAwait(false);
        if (revoked.IsError)
        {
            return revoked.Error;
        }

        var closed = connections.Cancel(request.Id);
        await sends.Refresh(CancellationToken.None).ConfigureAwait(false);   // why: the revoke is done, so a caller that hangs up doesn't stop it
        return new RevokeDeviceResponse(RemoteDeviceView.From(revoked.Value), closed);
    }
}
