using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Mate;

/// <summary>Where the Centralized Mate stands (Boards PR 8).</summary>
/// <param name="State">'running' when the agent runs and the forwarder listens, 'stale' when the agent runs but its forwarder is gone (the control plane restarted and has not brought the Mate back yet), else 'stopped': no session, or a session whose agent ended (issue 5955).</param>
/// <param name="Session">The Mate's tmux session name.</param>
/// <param name="ForwarderPort">The Mate forwarder's loopback port, or null while it is not listening.</param>
/// <param name="Socket">The tmux socket the session lives on.</param>
/// <param name="Attach">The command that attaches a terminal to the session, or null when there is no session. A session whose agent ended keeps it: that is how its last output is read.</param>
/// <param name="RexBlock">The live Rex terminal block id when the Mate runs natively in Rex, or null when running in tmux or stopped.</param>
/// <param name="Note">What the owner should know about the running Mate's last start, such as that it began a new conversation because the last one could not be resumed (issue 5966); else null.</param>
internal sealed record MateStatus(string State, string Session, int? ForwarderPort = null, string? Socket = null, string? Attach = null, string? RexBlock = null, string? Note = null)
{
    /// <summary>The answer as <paramref name="caller"/> gets it: a paired device learns the state and the session, and no port, tmux socket, Rex block or command of this machine.</summary>
    /// <param name="caller">Who asked.</param>
    /// <returns>The status for that caller.</returns>
    internal MateStatus SeenBy(CallerContext caller) => caller.RemoteDevice is null ? this : new MateStatus(State, Session);
}
