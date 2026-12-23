using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// The Mate's one session, natively in Rex or in tmux: whether it exists, whether its agent still runs, how to stop it and how its status reads.
/// The status and the restart share it, so they can't disagree on what "running" means (issue 5955).
/// </summary>
internal sealed class MateSeat(ISessionHost host, ISessionPanes panes, IMateRexHost? rexHost = null)
{
    private static readonly HostRef _session = new(HostKind.Tmux, MateSession.Name);

    /// <summary>Reads the session. It starts and stops nothing. A read that can't tell counts as an agent that runs (<see cref="MateSeatState.Unseen"/>).</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>What exists and whether its agent runs.</returns>
    internal async ValueTask<MateSeatState> Find(CancellationToken cancellationToken) =>
        await Confirm(cancellationToken).ConfigureAwait(false) ?? MateSeatState.Unseen;

    /// <summary>
    /// Reads the session for a step that may start a Mate or record one as ended: "no agent runs" counts only when Rex and tmux both say so, so that a host
    /// that does not answer never gets a second Mate beside the first (issue 5668) and never ends the record. A Rex session with the Mate's label counts as
    /// a running agent even before its block is placed.
    /// </summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>What exists and whether its agent runs; null when that can't be told.</returns>
    internal async ValueTask<MateSeatState?> Confirm(CancellationToken cancellationToken)
    {
        if (rexHost is not null && await rexHost.Find(cancellationToken).ConfigureAwait(false) is { } block)
        {
            return new MateSeatState(Exists: true, Alive: true, block);
        }

        var tmux = await Tmux(cancellationToken).ConfigureAwait(false);
        if (tmux is { Alive: true })
        {
            return tmux;
        }

        return (rexHost is null ? false : await rexHost.Presence(cancellationToken).ConfigureAwait(false)) switch
        {
            true => MateSeatState.Unseen,
            false => tmux,
            null => null,
        };
    }

    // The tmux session: null when tmux can't say whether it exists. It is started with remain-on-exit, so it outlives its agent. Only a pane tmux calls
    // dead counts as ended: an unanswered question about the pane does not.
    private async ValueTask<MateSeatState?> Tmux(CancellationToken cancellationToken)
    {
        if (await host.Exists(_session, cancellationToken).ConfigureAwait(false))
        {
            var ended = await panes.Running(_session, cancellationToken).ConfigureAwait(false) is false;
            return new MateSeatState(Exists: true, Alive: !ended);
        }

        return await host.PresenceOrNoHost(_session, cancellationToken).ConfigureAwait(false) is false ? MateSeatState.None : null;
    }

    /// <summary>
    /// <see cref="Find"/> for a step that may start a Mate: "no agent runs" counts only when Rex and tmux both say so, so that a host that does not
    /// answer never gets a second Mate beside the first (issue 5668). A Rex session with the Mate's label counts as there even before its block is placed.
    /// </summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>What exists and whether its agent runs; null when that can't be told.</returns>
    internal async ValueTask<MateSeatState?> Confirm(CancellationToken cancellationToken)
    {
        var at = await Find(cancellationToken).ConfigureAwait(false);
        if (at.Alive)
        {
            return at;
        }

        var sure = (rexHost is null || await rexHost.Presence(cancellationToken).ConfigureAwait(false) is false)
            && (at.Exists || await host.PresenceOrNoHost(_session, cancellationToken).ConfigureAwait(false) is false);
        return sure ? at : null;
    }

    /// <summary>Stops the Rex session and the tmux session, whichever exist.</summary>
    /// <param name="cancellationToken">Cancels the stop.</param>
    /// <returns>When both were asked.</returns>
    internal async ValueTask Stop(CancellationToken cancellationToken)
    {
        if (rexHost is not null)
        {
            await rexHost.Stop(cancellationToken).ConfigureAwait(false);
        }

        if (await host.Exists(_session, cancellationToken).ConfigureAwait(false))
        {
            _ = await host.Stop(_session, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The status of a session in the state <paramref name="at"/>.</summary>
    /// <param name="at">What <see cref="Find"/> read.</param>
    /// <param name="forwarderPort">The forwarder's port, or null while it is not listening.</param>
    /// <returns>'stopped' with no session or an ended agent, 'stale' with a live agent and no forwarder, else 'running'.</returns>
    internal MateStatus Status(MateSeatState at, int? forwarderPort)
    {
        // The session outlives the control plane, the forwarder and the launch secret do not: a live agent with no forwarder here can't reach its tools, so it reads 'stale'.
        var state = !at.Alive ? "stopped" : forwarderPort is null ? "stale" : "running";
        if (at.Rex is { } block)
        {
            return new MateStatus(state, MateSession.Name, forwarderPort, "rex", $"rex focus -s {block.Session} -b {block.Block}", block.Block);
        }

        // An ended agent keeps its attach command: that is how its last output is read.
        return new MateStatus(state, MateSession.Name, forwarderPort, panes.Socket, at.Exists ? string.Join(' ', host.AttachArgv(_session)) : null);
    }
}
