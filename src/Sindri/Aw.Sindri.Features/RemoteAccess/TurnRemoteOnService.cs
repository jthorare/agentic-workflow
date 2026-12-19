using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>Opens the remote port, then records that it is on. The port opens first: when it can't (SND-REMOTE-004), nothing is recorded and the next start doesn't try again.</summary>
/// <param name="store">Where the state is kept.</param>
/// <param name="listener">The remote port.</param>
/// <param name="reader">Builds the answer.</param>
/// <param name="callers">The current caller.</param>
internal sealed class TurnRemoteOnService(IPairedDeviceStore store, IRemoteListener listener, RemoteStatusReader reader, ICallerContextAccessor callers) : IService<TurnRemoteOnRequest, RemoteStatusResponse>
{
    public async ValueTask<Result<RemoteStatusResponse>> Handle(TurnRemoteOnRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.Refusal(callers, "Turning remote access on") is { } refused)
        {
            return refused;
        }

        var opened = await listener.Open(cancellationToken).ConfigureAwait(false);
        if (opened.IsError)
        {
            return opened.Error;
        }

        var written = await store.SetEnabled(enabled: true, callers.Current?.Actor ?? "none", cancellationToken).ConfigureAwait(false);
        return written.IsError ? written.Error : await reader.Read(cancellationToken).ConfigureAwait(false);
    }
}
