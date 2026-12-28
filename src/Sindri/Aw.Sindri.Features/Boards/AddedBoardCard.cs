using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>What became of one card of the list. It holds no text, so nothing in it needs a fence.</summary>
/// <param name="Id">The card.</param>
/// <param name="Added">False when an earlier call with this key had added it.</param>
internal sealed record AddedBoardCard(BoardCardId Id, bool Added);
