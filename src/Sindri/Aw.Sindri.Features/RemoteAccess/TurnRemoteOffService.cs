using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.PhonePush;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>Turns remote access off. It answers once nothing listens on the remote port and no remote connection is left.</summary>
/// <param name="access">Records it and closes the port.</param>
/// <param name="reader">Builds the answer.</param>
/// <param name="callers">The current caller.</param>
/// <param name="sends">Ends the notifications that are still on their way.</param>
internal sealed class TurnRemoteOffService(RemoteSwitch access, RemoteStatusReader reader, ICallerContextAccessor callers, PhoneSends sends)
    : IService<TurnRemoteOffRequest, RemoteStatusResponse>
{
    public async ValueTask<Result<RemoteStatusResponse>> Handle(TurnRemoteOffRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.Refusal(callers, "Turning remote access off") is { } refused)
        {
            return refused;
        }

        var turned = await access.Off(callers.Current?.Actor ?? "none").ConfigureAwait(false);
        await sends.StopAll().ConfigureAwait(false);   // also when the off could not be recorded
        return turned.IsError ? turned.Error : await reader.Read(cancellationToken).ConfigureAwait(false);
    }
}
