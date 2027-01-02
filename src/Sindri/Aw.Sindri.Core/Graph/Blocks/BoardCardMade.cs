using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What <see cref="IBoardWritePort.UpsertCard"/> added or updated.</summary>
/// <param name="CardId">The stored card id.</param>
/// <param name="BoardId">The card's board id.</param>
/// <param name="Column">The card's current column.</param>
/// <param name="Version">The card's version after the write.</param>
/// <param name="Changed">True when the write added or updated the card; false when it was already up to date.</param>
public sealed record BoardCardMade(BoardCardId CardId, BoardId BoardId, string Column, long Version, bool Changed)
{
    /// <summary>True when this is a card of other work that already holds <see cref="BoardCardToUpsert.Evidence"/>, so nothing was written.</summary>
    public bool HeldElsewhere { get; init; }
}
