using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>The answer of a call that adds several cards.</summary>
/// <param name="Accepted">The command id and the sequence of the last event the call recorded; 0 when it recorded none.</param>
/// <param name="Cards">The cards in the order of the list.</param>
internal sealed record AddBoardCardsResponse(CommandAccepted Accepted, IReadOnlyList<AddedBoardCard> Cards);
