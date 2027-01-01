namespace Aw.Sindri.Features.Boards;

/// <summary>The agents a person can pick. The model picker, the switch and the order of the agents read this one form (issue 5696).</summary>
/// <param name="Agents">The agents in the order a card offers them, then Cursor when the agent catalog has it.</param>
internal sealed record ListAgentChoicesResponse(IReadOnlyList<AgentChoice> Agents);
