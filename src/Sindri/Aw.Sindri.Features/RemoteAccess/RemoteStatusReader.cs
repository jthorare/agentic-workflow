using Aw.Kernel;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>Builds the status from the stored state, the listener and the devices: the one place the remote slices share.</summary>
/// <param name="store">The state and the devices.</param>
/// <param name="listener">The remote port.</param>
/// <param name="builds">Names the build that answers.</param>
/// <param name="connections">Knows an off that could not be recorded.</param>
/// <param name="wrongCodes">Counts the wrong pair codes past the limit.</param>
internal sealed class RemoteStatusReader(IPairedDeviceStore store, IRemoteListener listener, IBuildStamps builds, RemoteConnections connections, RemoteWrongCodes wrongCodes)
{
    /// <summary>Why the port is closed after an off that could not be recorded.</summary>
    internal const string UnrecordedOff = "'sindri remote off' closed it, but that isn't recorded, so the next start opens it again (fix: run 'sindri remote off' again)";

    internal async ValueTask<Result<RemoteStatusResponse>> Read(CancellationToken cancellationToken)
    {
        var state = await store.State(cancellationToken).ConfigureAwait(false);
        if (state.IsError)
        {
            return state.Error;
        }

        var install = await store.InstallKey(cancellationToken).ConfigureAwait(false);
        if (install.IsError)
        {
            return install.Error;
        }

        var devices = await store.Devices(cancellationToken).ConfigureAwait(false);
        return devices.IsError
            ? devices.Error
            : new RemoteStatusResponse(state.Value.Enabled, Running: true, listener.Listening,
                state.Value.Enabled && !listener.Listening ? connections.Off ? UnrecordedOff : listener.ClosedReason : null, listener.Port, install.Value, builds.Running() ?? "dev",
                RemoteTunnel.Command(listener.Port, listener.SshTarget), RemoteTunnel.Url(listener.Port), [.. devices.Value.Select(RemoteDeviceView.From)])
            { WrongCodesRefused = wrongCodes.Refused is > 0 and var refused ? refused : null };
    }
}
