using Aw.Sindri.Contracts.Worktrees;

namespace Aw.Sindri.Ui.Tests.Worktrees;

/// <summary>Worktrees for the Worktrees page's tests, as GET /sindri/worktrees serves them.</summary>
internal static class Wt
{
    /// <summary>A tracked worktree of the repo 'aw' at /wt/&lt;branch&gt;.</summary>
    internal static WorktreeView Tracked(string id, string branch, bool dirty = false, bool reclaimable = false, string repo = "aw") =>
        new(id, "/wt/" + branch, repo, branch, "git_worktree", reclaimable, Tracked: true, dirty, Merged: reclaimable, Missing: false, "human:owner");

    /// <summary>A worktree nobody tracks, under the repo's .claude/worktrees.</summary>
    internal static WorktreeView Orphan(string name) =>
        new(WorktreeId: null, "/repos/aw/.claude/worktrees/" + name, "aw", string.Empty, string.Empty, Reclaimable: false, Tracked: false, Dirty: false, Merged: false, Missing: false, string.Empty);
}
