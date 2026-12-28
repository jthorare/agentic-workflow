namespace Aw.Sindri.Features.Boards;

/// <summary>Agents that ended together, and the cards to bring them back for.</summary>
/// <param name="Ended">All that ended.</param>
/// <param name="Cards">The cards whose agents were at work.</param>
internal sealed record EndedAgentGroup(AgentsEndedTogether Ended, IReadOnlyList<EndedAgentCard> Cards);
