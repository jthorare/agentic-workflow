using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Worktrees;

/// <summary>One worktree as 'sindri worktree' and the MCP tools answer it.</summary>
/// <param name="WorktreeId">The tracked id ('wt_…'); null for a worktree nobody tracks.</param>
/// <param name="Path">The absolute path.</param>
/// <param name="Repo">The profile's repo name.</param>
/// <param name="Branch">The branch it checks out (empty when unknown).</param>
/// <param name="Strategy">'git_worktree' or 'clove'; empty for an untracked one.</param>
/// <param name="Reclaimable">A sweep may remove it: clean, and its branch is merged.</param>
/// <param name="Tracked">The manager made it.</param>
/// <param name="Dirty">It has uncommitted or untracked files.</param>
/// <param name="Merged">Its branch is merged into the repo's main branch.</param>
/// <param name="Missing">The folder is gone; only the record is left.</param>
/// <param name="Owner">The actor that made it; empty for an untracked one.</param>
/// <param name="BaseCommit">The 40-hex commit the tree was made from; null for an untracked one, and from a server that predates it (such a server ignores the base a create names, so 'sindri worktree create --base' fails without it).</param>
/// <param name="DiskBytes">Its size on disk in bytes, as the background measure last found it; null until it was measured, and for a folder that is gone (issue 5042).</param>
/// <param name="PrState">The state of its branch's pull request in words ('open', 'draft', 'merged', 'closed'), from the stored PR records; null when it has none or the records can't say.</param>
/// <param name="Session">The ref ('&lt;provider&gt;/&lt;id&gt;') of the live agent session that works in it; null when none does.</param>
/// <param name="RemovingSince">When a remove of it began that still runs (git is deleting it); null when none runs. Until that remove ends, another remove and a create in its folder are SND-WT-007.</param>
/// <param name="ReadAt">When the state was read, in a cached list only (issue 6005); null otherwise and for a tree nobody read yet.</param>
/// <param name="Pending">A cached list has not read it yet (issue 6005): NotRead is true too, and a later list will have it.</param>
/// <param name="NotRead">The list could not read it within its time limit (issue 5497): Dirty is true and Reclaimable false, because nobody knows what it holds. False from a server that predates it.</param>
public sealed record WorktreeView(
    WorktreeId? WorktreeId, string Path, string Repo, string Branch, string Strategy, bool Reclaimable, bool Tracked, bool Dirty, bool Merged, bool Missing, string Owner,
    string? BaseCommit = null, long? DiskBytes = null, string? PrState = null, string? Session = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool NotRead = false,
    DateTimeOffset? RemovingSince = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ReadAt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Pending = false)
{
    /// <summary>Why the last cleanup pass left this worktree of an ended run (issue 6199), or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Kept { get; init; }
}
