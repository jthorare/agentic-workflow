using System.Collections.Frozen;

namespace Aw.Sindri.Core.Mate;

/// <summary>
/// The MCP tools the Centralized Mate may list and call on its dedicated <c lang="text">/sindri/mate/mcp</c> route:
/// full cross-board visibility and labor orchestration (boards, cards, bindings, context graph, workflows, worktrees,
/// PR waits, agent launches, queue, items, projects, todos, and memory) without needing a repo header, while keeping
/// credential/connection/toolkit management and destructive infrastructure tools off-limits.
/// </summary>
public static class MateToolPolicy
{
    private static readonly FrozenSet<string> _allowed = FrozenSet.Create(StringComparer.Ordinal,
        "sindri_status", "sindri_queue", "sindri_item", "sindri_item_timeline", "sindri_pending_decisions", "sindri_job",
        "sindri_projects", "sindri_todos", "sindri_todo", "sindri_request", "sindri_handoff",
        "board_list", "board_get", "board_pr_radar", "board_create", "board_sync_linear",
        "board_card_get", "board_card_upsert", "board_card_link", "board_card_move", "board_card_reopen", "board_card_hands_off",
        "board_bindings_list", "board_binding_save", "board_binding_set_state", "board_settings_update",
        "context_query", "context_node", "context_neighbors",
        "workflow_list", "workflow_get", "workflow_runs", "workflow_run_get", "workflow_run", "workflow_rerun", "workflow_cancel", "workflow_answer",
        "workflow_replace", "workflow_activate", "workflow_validate",
        "worktree_create", "worktree_list", "worktree_release", "pr_wait",
        "agents_start", "agents_worktree_remove",
        "memory_list", "memory_search", "memory_create", "memory_write", "memory_forget");

    /// <summary>The allowed tool names.</summary>
    public static IReadOnlyCollection<string> Allowed => _allowed.Items;

    /// <summary>Whether the Mate may list and call <paramref name="tool"/>.</summary>
    /// <param name="tool">The tool's name.</param>
    /// <returns>True for a name on the list.</returns>
    public static bool Allows(string tool) => _allowed.Contains(tool);
}
