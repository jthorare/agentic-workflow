using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>A board's auto-move flag and its column-to-workflow bindings (issue 5524).</summary>
/// <param name="Board">The board id.</param>
/// <param name="AutoMove">True when bound workflows may automatically move cards on success.</param>
/// <param name="Bindings">Every binding configured on this board, ordered by column, event, workflow and id.</param>
/// <param name="Circles">One sentence for each circle the active bindings form, naming its columns and workflows (issue 5567); a save refuses a new one, so these were saved earlier.</param>
internal sealed record ListBoardBindingsResponse(BoardId Board, bool AutoMove, IReadOnlyList<BoardBindingRow> Bindings, IReadOnlyList<string> Circles);
