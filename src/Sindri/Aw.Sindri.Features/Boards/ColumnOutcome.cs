using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>A recorded word of a card's agent on its column's skill.</summary>
/// <param name="Card">The card.</param>
/// <param name="Run">Where the card stood in the column's skills.</param>
/// <param name="Report">The word.</param>
/// <param name="Note">The agent's scrubbed note.</param>
/// <param name="Sequence">The record's place in the ledger.</param>
internal sealed record ColumnOutcome(BoardCardId Card, ColumnSequence Run, ColumnReport Report, string? Note, long Sequence);
