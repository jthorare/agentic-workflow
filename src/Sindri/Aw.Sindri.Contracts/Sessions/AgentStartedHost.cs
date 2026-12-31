namespace Aw.Sindri.Contracts.Sessions;

/// <summary>Where a started session runs.</summary>
/// <param name="Socket">The tmux socket.</param>
/// <param name="Session">The tmux session's name.</param>
/// <param name="Pane">The pane id, %N.</param>
public sealed record AgentStartedHost(string Socket, string Session, string Pane);
