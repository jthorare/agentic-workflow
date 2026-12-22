using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>Turns remote access on. When the port can't open (SND-REMOTE-004), nothing is recorded, so what was recorded before still decides what the next start does.</summary>
/// <param name="access">Opens the port and records it.</param>
/// <param name="reader">Builds the answer.</param>
/// <param name="callers">The current caller.</param>
internal sealed class TurnRemoteOnService(RemoteSwitch access, RemoteStatusReader reader, ICallerContextAccessor callers) : IService<TurnRemoteOnRequest, RemoteStatusResponse>
{
    public async ValueTask<Result<RemoteStatusResponse>> Handle(TurnRemoteOnRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessKeyboard(callers, "Turning remote access on") is { } refused)
        {
            return refused;
        }

        var turned = await access.On(callers.Current?.Actor ?? "none", cancellationToken).ConfigureAwait(false);
        return turned.IsError ? turned.Error : await reader.Read(cancellationToken).ConfigureAwait(false);
    }
}
