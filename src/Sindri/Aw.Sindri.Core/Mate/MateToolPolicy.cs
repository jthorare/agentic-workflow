using System.Collections.Frozen;

namespace Aw.Sindri.Core.Mate;

/// <summary>
/// The MCP tools the Mate may list and call (Boards PR 8): reads only. The Mate summarizes the boards, the NeedsYou queue, workflow runs and the open-PR radar for the owner;
/// it files, moves, starts and answers nothing, so every tool here is read-only (a test proves each one has the read-only hint) and a toolkit's tools are never in it. The host checks
/// this list before it looks up any tool, so a name outside it never reaches a handler.
/// </summary>
public static class MateToolPolicy
{
    private static readonly FrozenSet<string> _allowed = FrozenSet.Create(StringComparer.Ordinal,
        "sindri_status", "sindri_queue", "sindri_item", "sindri_item_timeline", "sindri_pending_decisions", "sindri_job", "sindri_projects", "sindri_todos",
        "board_list", "board_get", "board_card_get", "board_bindings_list", "board_pr_radar",
        "workflow_list", "workflow_get", "workflow_runs", "workflow_run_get",
        "memory_list", "memory_search");

    /// <summary>The allowed tool names.</summary>
    public static IReadOnlyCollection<string> Allowed => _allowed.Items;

    /// <summary>Whether the Mate may list and call <paramref name="tool"/>.</summary>
    /// <param name="tool">The tool's name.</param>
    /// <returns>True for a name on the list.</returns>
    public static bool Allows(string tool) => _allowed.Contains(tool);
}
