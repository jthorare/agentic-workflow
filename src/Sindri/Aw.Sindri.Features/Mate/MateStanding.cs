using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>Where the Mate stands, as its status route answers it and as a start reads it before it touches anything.</summary>
internal static class MateStanding
{
    private static HostRef Tmux => new(HostKind.Tmux, MateSession.Name);

    /// <summary>
    /// <see cref="Read"/> for a start that may not replace a Mate: "stopped" counts only when Rex and tmux both say there is none. A Rex session with the
    /// Mate's label counts as there even before its block is placed.
    /// </summary>
    internal static async ValueTask<Result<MateStatus>> ReadForStart(ISessionHost host, ISessionPanes panes, IMateForwarder forwarder, IMateRexHost? rexHost, CancellationToken cancellationToken)
    {
        var status = await Read(host, panes, forwarder, rexHost, cancellationToken).ConfigureAwait(false);
        if (!string.Equals(status.State, "stopped", StringComparison.Ordinal))
        {
            return status;
        }

        var none = (rexHost is null || await rexHost.Presence(cancellationToken).ConfigureAwait(false) is false)
            && await host.PresenceOrNoHost(Tmux, cancellationToken).ConfigureAwait(false) is false;
        return none ? status : SindriErrors.MateStandingUnknown.With("Sindri can't tell right now whether the Mate is running. Nothing was started or stopped. Try again.");
    }

    internal static async ValueTask<MateStatus> Read(ISessionHost host, ISessionPanes panes, IMateForwarder forwarder, IMateRexHost? rexHost, CancellationToken cancellationToken)
    {
        if (rexHost is not null && await rexHost.Find(cancellationToken).ConfigureAwait(false) is { } rexBlock)
        {
            var rexState = forwarder.Port is null ? "stale" : "running";
            return new MateStatus(rexState, MateSession.Name, forwarder.Port, "rex", $"rex focus -s {rexBlock.Session} -b {rexBlock.Block}", rexBlock.Block);
        }

        var session = Tmux;
        var exists = await host.Exists(session, cancellationToken).ConfigureAwait(false);
        // The session outlives the control plane, the forwarder and the launch secret do not: a session with no forwarder here can't reach its tools, so it reads 'stale'.
        var state = !exists ? "stopped" : forwarder.Port is null ? "stale" : "running";
        return new MateStatus(state, MateSession.Name, forwarder.Port, panes.Socket, exists ? string.Join(' ', host.AttachArgv(session)) : null);
    }
}
