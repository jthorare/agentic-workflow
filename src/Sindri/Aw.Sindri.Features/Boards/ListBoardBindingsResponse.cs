using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>A board's auto-move flag and its column-to-workflow bindings (issue 5524).</summary>
/// <param name="Board">The board id.</param>
/// <param name="AutoMove">True when bound workflows may automatically move cards on success.</param>
/// <param name="Bindings">Every binding that starts a workflow, ordered by column, event, workflow and id.</param>
/// <param name="SkillRules">The column rules that hold skills, in the same order. Apart, because an app from before them refuses the whole list at a row without a workflow.</param>
/// <param name="Circles">One sentence for each circle the active bindings form, naming its columns and workflows (issue 5567); a save refuses a new one, so these were saved earlier.</param>
internal sealed record ListBoardBindingsResponse(BoardId Board, bool AutoMove, IReadOnlyList<BoardBindingRow> Bindings, IReadOnlyList<string> Circles, IReadOnlyList<BoardBindingRow> SkillRules);
