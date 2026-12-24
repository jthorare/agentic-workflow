using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.CreateWorktree;
using Aw.Sindri.Features.RemoveWorktree;
using Aw.Sindri.Features.SweepWorktrees;

namespace Aw.Sindri.Host.Catalog;

/// <summary>
/// The worktree manager (D13): create and remove are Desk class and an agent session may run them (SessionOk), the way the MCP worktree_create and worktree_release tools do; the services hold a session to its own repo,
/// its own worktrees and the quota. The sweep is Desk class too, so a session may run it; the service holds it to the trees that session may touch. The list is a query and has no row.
/// </summary>
internal static class WorktreeRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        new(ActionId.From("CreateWorktree"), typeof(CreateWorktreeRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/worktrees", ShellRows.Form("sindri worktree create <branch> [--base <ref>] [--reuse-clean] [--repo <r>] [--issue <key>]"), "ready", SessionOk: true),
        new(ActionId.From("RemoveWorktree"), typeof(RemoveWorktreeRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: true, ReadsViews: false, Shortcut: null,
            "DELETE", "/sindri/worktrees/{worktreeId}", ShellRows.Form("sindri worktree remove <worktreeId>"), "ready", SessionOk: true),
        new(ActionId.From("SweepWorktrees"), typeof(SweepWorktreesRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: true, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/worktrees/sweep", ShellRows.Form("sindri worktree sweep [--repo <r>] [--apply]"), "ready"),
    ];
}
