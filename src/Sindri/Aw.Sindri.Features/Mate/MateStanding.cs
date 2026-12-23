using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>Where the Mate stands, as its status route answers it and as a start reads it before it touches anything.</summary>
internal static class MateStanding
{
    internal static async ValueTask<MateStatus> Read(ISessionHost host, ISessionPanes panes, IMateForwarder forwarder, IMateRexHost? rexHost, CancellationToken cancellationToken)
    {
        if (rexHost is not null && await rexHost.Find(cancellationToken).ConfigureAwait(false) is { } rexBlock)
        {
            var rexState = forwarder.Port is null ? "stale" : "running";
            return new MateStatus(rexState, MateSession.Name, forwarder.Port, "rex", $"rex focus -s {rexBlock.Session} -b {rexBlock.Block}", rexBlock.Block);
        }

        var session = new HostRef(HostKind.Tmux, MateSession.Name);
        var exists = await host.Exists(session, cancellationToken).ConfigureAwait(false);
        // The session outlives the control plane, the forwarder and the launch secret do not: a session with no forwarder here can't reach its tools, so it reads 'stale'.
        var state = !exists ? "stopped" : forwarder.Port is null ? "stale" : "running";
        return new MateStatus(state, MateSession.Name, forwarder.Port, panes.Socket, exists ? string.Join(' ', host.AttachArgv(session)) : null);
    }
}
