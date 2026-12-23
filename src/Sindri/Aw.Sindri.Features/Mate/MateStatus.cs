using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Mate;

/// <summary>Where the Centralized Mate stands (Boards PR 8).</summary>
/// <param name="State">'running' when the session exists and the forwarder listens, 'stale' when the session exists but its forwarder is gone (the control plane restarted: restart the Mate), else 'stopped'.</param>
/// <param name="Session">The Mate's tmux session name.</param>
/// <param name="ForwarderPort">The Mate forwarder's loopback port, or null while it is not listening.</param>
/// <param name="Socket">The tmux socket the session lives on.</param>
/// <param name="Attach">The command that attaches a terminal to the session, or null when it is stopped.</param>
/// <param name="RexBlock">The live Rex terminal block id when the Mate runs natively in Rex, or null when running in tmux or stopped.</param>
/// <param name="Provider">The agent whose session it is, for a paired device: what it opens a terminal by. Null for every other caller.</param>
internal sealed record MateStatus(string State, string Session, int? ForwarderPort = null, string? Socket = null, string? Attach = null, string? RexBlock = null, string? Provider = null)
{
    /// <summary>The answer as <paramref name="caller"/> gets it: a paired device learns which session to open, and no port, tmux socket, Rex block or command of this machine.</summary>
    /// <param name="caller">Who asked.</param>
    /// <returns>The status for that caller.</returns>
    internal MateStatus SeenBy(CallerContext caller) => caller.RemoteDevice is null ? this : new MateStatus(State, Session, Provider: "claude-code");
}
