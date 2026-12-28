namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>GET /sindri/boards/{board}/agents: the agents a new card can start with (issue 7014).</summary>
internal sealed record BoardAgentsView(IReadOnlyList<CardSeatChoiceView>? Agents = null);
