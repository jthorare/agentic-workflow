using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>Payload of 'board.settings.updated' (issue 5248): updates board-level automation settings such as AutoMove.</summary>
/// <param name="Board">The board id.</param>
/// <param name="AutoMove">Whether bound workflows may automatically move cards to their outcome destination.</param>
public sealed record BoardSettingsUpdated(BoardId Board, bool AutoMove);
