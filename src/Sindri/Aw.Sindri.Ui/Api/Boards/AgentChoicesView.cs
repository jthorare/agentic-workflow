namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>GET /sindri/agent-choices: the agents a person can pick, in the order to show them (issue 5696).</summary>
internal sealed record AgentChoicesView(IReadOnlyList<AgentChoiceView>? Agents = null);
