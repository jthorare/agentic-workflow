namespace Aw.Sindri.Contracts.Worktrees;

/// <summary>One worktree as GET /sindri/worktrees serves it. The last three parts are optional: a build that doesn't serve them leaves them null and the page hides their words.</summary>
/// <param name="WorktreeId">The tracked id ('wt_…'); null for a worktree nobody tracks.</param>
/// <param name="Path">The absolute path.</param>
/// <param name="Repo">The profile's repo name.</param>
/// <param name="Branch">The branch it checks out; empty when unknown.</param>
/// <param name="Strategy">'git_worktree' or 'clove'; empty for an untracked one.</param>
/// <param name="Reclaimable">A sweep may remove it: clean, and its branch is merged.</param>
/// <param name="Tracked">The manager made it.</param>
/// <param name="Dirty">It has uncommitted or untracked files.</param>
/// <param name="Merged">Its branch is merged into the repo's main branch.</param>
/// <param name="Missing">The folder is gone; only the record is left.</param>
/// <param name="Owner">The actor that made it; empty for an untracked one.</param>
/// <param name="DiskBytes">Its size on disk in bytes; null when not served.</param>
/// <param name="PrState">The state of its branch's pull request in words ('open', 'merged'); null when not served or it has none.</param>
/// <param name="Session">The ref of the agent session bound to it; null when none is.</param>
/// <param name="RemovingSince">When a remove of it began that still runs; null when none runs or not served.</param>
/// <param name="NotRead">The server could not read it within its time limit, so Dirty is true without anybody having seen a change; false when not served.</param>
/// <param name="ReadAt">When the server read its state, in a list from memory; null otherwise and for a tree nobody read yet.</param>
/// <param name="Pending">The server has not read it yet: a later list will have it; false when not served.</param>
public sealed record WorktreeView(
    string? WorktreeId,
    string Path,
    string Repo,
    string Branch,
    string Strategy,
    bool Reclaimable,
    bool Tracked,
    bool Dirty,
    bool Merged,
    bool Missing,
    string Owner,
    long? DiskBytes = null,
    string? PrState = null,
    string? Session = null,
    bool NotRead = false,
    DateTimeOffset? RemovingSince = null,
    DateTimeOffset? ReadAt = null,
    bool Pending = false);
