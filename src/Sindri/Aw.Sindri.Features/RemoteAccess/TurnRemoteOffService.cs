using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>Turns remote access off. It answers once nothing listens on the remote port and no remote connection is left.</summary>
/// <param name="access">Records it and closes the port.</param>
/// <param name="reader">Builds the answer.</param>
/// <param name="callers">The current caller.</param>
internal sealed class TurnRemoteOffService(RemoteSwitch access, RemoteStatusReader reader, ICallerContextAccessor callers)
    : IService<TurnRemoteOffRequest, RemoteStatusResponse>
{
    public async ValueTask<Result<RemoteStatusResponse>> Handle(TurnRemoteOffRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessKeyboard(callers, "Turning remote access off") is { } refused)
        {
            return refused;
        }

        var turned = await access.Off(callers.Current?.Actor ?? "none").ConfigureAwait(false);
        return turned.IsError ? turned.Error : await reader.Read(cancellationToken).ConfigureAwait(false);
    }
}
