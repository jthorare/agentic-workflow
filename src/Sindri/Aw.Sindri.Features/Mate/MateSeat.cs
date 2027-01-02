using Aw.Kernel.Registration;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// The Mate's one session, natively in Rex or in tmux: whether it exists, whether its agent still runs, how to stop it and how its status reads.
/// The status and the restart share it, so they can't disagree on what "running" means (issue 5955).
/// </summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class MateSeat(ISessionHost host, ISessionPanes panes, IMateRexHost? rexHost = null)
{
    private static readonly HostRef _session = new(HostKind.Tmux, MateSession.Name);

    /// <summary>The placed Rex block, when Rex can confirm one.</summary>
    internal ValueTask<MateRexBlock?> FindRex(CancellationToken cancellationToken) => rexHost?.Find(cancellationToken) ?? default;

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
        if (await FindRex(cancellationToken).ConfigureAwait(false) is { } block)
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

    // The tmux session: null when tmux can't say whether it exists or its agent runs. It is started with remain-on-exit, so it outlives its agent. Only a pane tmux calls
    // dead counts as ended: an unanswered question about the pane does not.
    private async ValueTask<MateSeatState?> Tmux(CancellationToken cancellationToken)
    {
        if (await host.Exists(_session, cancellationToken).ConfigureAwait(false))
        {
            var running = await panes.Running(_session, cancellationToken).ConfigureAwait(false);
            return running is { } alive ? new MateSeatState(Exists: true, Alive: alive) : null;
        }

        return await host.PresenceOrNoHost(_session, cancellationToken).ConfigureAwait(false) is false ? MateSeatState.None : null;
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
    /// <param name="forwarder">The listener in this control plane.</param>
    /// <param name="record">The launch and port saved when the Mate started.</param>
    /// <returns>A live agent is stale until its own forwarder is available.</returns>
    internal MateStatus Status(MateSeatState at, IMateForwarder forwarder, MateRecord? record)
    {
        var running = at.Alive && record?.Matches(forwarder, at.Rex) == true;
        var state = !at.Alive ? "stopped" : running ? "running" : "stale";
        var status = at.Rex is { } block
            ? new MateStatus(state, MateSession.Name, forwarder.Port, "rex", $"rex focus -s {block.Session} -b {block.Block}", block.Block)
            : new MateStatus(state, MateSession.Name, forwarder.Port, panes.Socket, at.Exists ? string.Join(' ', host.AttachArgv(_session)) : null);
        return running && record is not null ? status.With(record) : status;
    }
}
