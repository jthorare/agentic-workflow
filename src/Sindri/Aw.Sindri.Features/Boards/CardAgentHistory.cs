using System.Collections.Frozen;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the cards' history says about their agents.</summary>
/// <param name="Sessions">The card of each linked session's id.</param>
/// <param name="Entered">When each card came into the column it is in.</param>
internal sealed record CardAgentHistory(FrozenDictionary<string, BoardCardId> Sessions, FrozenDictionary<BoardCardId, DateTimeOffset> Entered)
{
    /// <summary>Whether an agent holds no slot because its card is finished. An agent a finished column's own skill asked for does hold one.</summary>
    /// <param name="card">The card.</param>
    /// <param name="place">Where it is.</param>
    /// <param name="requestedAt">When the agent was asked for.</param>
    /// <returns>True for an archived card, and for an agent from before the card came into its finished column.</returns>
    internal bool Freed(BoardCardId card, CardAgentPlace place, DateTimeOffset requestedAt) =>
        place.Archived || (place.Finished && !(Entered.TryGetValue(card, out var entered) && requestedAt >= entered));
}
