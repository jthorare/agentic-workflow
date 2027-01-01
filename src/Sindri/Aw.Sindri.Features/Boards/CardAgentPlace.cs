using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>Where a card is, as the limit on agents at a time needs it.</summary>
/// <param name="Board">Its board.</param>
/// <param name="Archived">Whether it is off the board.</param>
/// <param name="Finished">Whether its column is named as a finished one.</param>
internal readonly record struct CardAgentPlace(BoardId Board, bool Archived, bool Finished);
