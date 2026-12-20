namespace Aw.Sindri.Features.Mate;

/// <summary>Where the Centralized Mate stands (Boards PR 8).</summary>
/// <param name="State">'running' when the Mate's session exists, else 'stopped'.</param>
/// <param name="Session">The Mate's tmux session name.</param>
/// <param name="ForwarderPort">The Mate forwarder's loopback port, or null while it is not listening.</param>
/// <param name="Socket">The tmux socket the session lives on.</param>
/// <param name="Attach">The command that attaches a terminal to the session, or null when it is stopped.</param>
internal sealed record MateStatus(string State, string Session, int? ForwarderPort, string Socket, string? Attach);
