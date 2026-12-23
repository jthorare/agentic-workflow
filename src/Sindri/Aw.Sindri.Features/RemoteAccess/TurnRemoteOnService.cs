using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>Turns remote access on, for a person or a session that holds this start's token, so not a sandboxed one. When the port can't open (SND-REMOTE-004), nothing is recorded, so what was recorded before still decides what the next start does.</summary>
/// <param name="access">Opens the port and records it.</param>
/// <param name="reader">Builds the answer.</param>
/// <param name="callers">The current caller.</param>
internal sealed class TurnRemoteOnService(RemoteSwitch access, RemoteStatusReader reader, ICallerContextAccessor callers) : IService<TurnRemoteOnRequest, RemoteStatusResponse>
{
    public async ValueTask<Result<RemoteStatusResponse>> Handle(TurnRemoteOnRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.Refusal(callers, "Turning remote access on") is { } refused)
        {
            return refused;
        }

        // why: the owner turns remote access off when something looks wrong; a sandboxed session must not open it again, and only a caller proven to read Sindri's home is not one
        if (callers.Current is not { Class: CallerClass.Human } and not { HoldsHomeToken: true })
        {
            return SindriErrors.AuthRefused.With(
                "Sindri can't tell that this caller runs outside a sandbox, so it leaves remote access off (fix: run 'sindri remote on' in your own terminal, or in an agent session that isn't sandboxed)");
        }

        var turned = await access.On(callers.Current?.Actor ?? "none", cancellationToken).ConfigureAwait(false);
        return turned.IsError ? turned.Error : await reader.Read(cancellationToken).ConfigureAwait(false);
    }
}
