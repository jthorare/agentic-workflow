namespace Aw.Sindri.Contracts.Boards;

/// <summary>What GET /sindri/mate and POST /sindri/mate/restart answer: where the Centralized Mate stands.</summary>
/// <param name="State">'running' when the session exists and the forwarder listens, 'stale' when the session exists but its forwarder is gone, else 'stopped' (no session, or its agent ended).</param>
/// <param name="Session">The Mate's tmux session name; it is also the id the terminal route takes.</param>
/// <param name="ForwarderPort">The Mate forwarder's loopback port, or null while it is not listening.</param>
/// <param name="Socket">The tmux socket the session lives on.</param>
/// <param name="Attach">The command that attaches a terminal to the session, or null when it is stopped.</param>
/// <param name="RexBlock">The live Rex terminal block id when hosted natively in Rex, or null.</param>
/// <param name="Note">Why the running Mate began a new conversation instead of resuming its last one, or null (issue 5966).</param>
/// <param name="Provider">The wire id of the agent running as the Mate (issue 5696), or null when stopped or unknown.</param>
/// <param name="Model">The model the running Mate was started on (issue 5696), or null for its default or when stopped.</param>
public sealed record MateStatusView(
    string State,
    string Session,
    int? ForwarderPort = null,
    string? Socket = null,
    string? Attach = null,
    string? RexBlock = null,
    string? Note = null,
    string? Provider = null,
    string? Model = null)
{
    /// <summary>True when the session exists but its forwarder is gone, so its tools fail until a restart.</summary>
    public bool IsStale => string.Equals(State, "stale", StringComparison.Ordinal);

    /// <summary>True when the Mate's session exists and its forwarder listens.</summary>
    public bool IsRunning => string.Equals(State, "running", StringComparison.Ordinal);
}
