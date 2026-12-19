using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>
/// Records that remote access is off, then closes the port and cancels every open remote connection. The record comes first, like a revoke: the gate re-reads
/// it for each request, so a request that slips in before the port closes is refused, and one already running is cancelled.
/// </summary>
/// <param name="store">Where the state is kept.</param>
/// <param name="listener">The remote port.</param>
/// <param name="connections">The open remote connections.</param>
/// <param name="reader">Builds the answer.</param>
/// <param name="callers">The current caller.</param>
internal sealed class TurnRemoteOffService(IPairedDeviceStore store, IRemoteListener listener, RemoteConnections connections, RemoteStatusReader reader, ICallerContextAccessor callers)
    : IService<TurnRemoteOffRequest, RemoteStatusResponse>
{
    public async ValueTask<Result<RemoteStatusResponse>> Handle(TurnRemoteOffRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.Refusal(callers, "Turning remote access off") is { } refused)
        {
            return refused;
        }

        var written = await store.SetEnabled(enabled: false, callers.Current?.Actor ?? "none", cancellationToken).ConfigureAwait(false);
        if (written.IsError)
        {
            return written.Error;
        }

        _ = connections.CancelAll();
        var closed = await listener.Close(cancellationToken).ConfigureAwait(false);
        _ = connections.CancelAll();   // a request accepted while the port was closing
        return closed.IsError ? closed.Error : await reader.Read(cancellationToken).ConfigureAwait(false);
    }
}
