using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Board-level inputs used to resolve column-aware quick actions for every stored card.</summary>
/// <param name="Columns">Ordered column names on the board.</param>
/// <param name="Bindings">Every stage-to-workflow binding configured on the board.</param>
/// <param name="ActiveWorkflows">Active workflow slugs available on Sindri (used for convention stage workflows).</param>
internal sealed record BoardCardQuickActionContext(
    IReadOnlyList<string> Columns,
    IReadOnlyList<BoardBindingRowView> Bindings,
    IReadOnlySet<string> ActiveWorkflows)
{
    private static readonly HashSet<string> _emptySet = new(StringComparer.OrdinalIgnoreCase);

    internal static BoardCardQuickActionContext Empty { get; } = new([], [], _emptySet);
}
