namespace Aw.Sindri.Contracts.Boards;

/// <summary>GET /sindri/boards/{board}/agents: the agents a new card can start with (issue 7014).</summary>
public sealed record BoardAgentsView(IReadOnlyList<CardSeatChoiceView>? Agents = null);
