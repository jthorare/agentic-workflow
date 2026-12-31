namespace Aw.Sindri.Contracts.Boards;

/// <summary>GET /sindri/agent-choices: the agents a person can pick, in the order to show them (issue 5696).</summary>
public sealed record AgentChoicesView(IReadOnlyList<AgentChoiceView>? Agents = null);
