using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A PR closed or merged and Sindri tracks worktrees for it (D14): the named worktrees become reclaimable, and the clean sweep may remove them (never forced).</summary>
/// <param name="Pr">The PR ('owner/name#42').</param>
/// <param name="Merged">Whether it merged; null when the reader could not tell (it left the open list).</param>
/// <param name="Reason">Why the sweep may act on it: the worktree was bound to the PR, or the PR came from a branch of the same repo.</param>
/// <param name="Worktrees">The tracked worktrees it releases.</param>
public sealed record BoardPrClosed(string Pr, bool? Merged, BoardPrCloseReason Reason, IReadOnlyList<WorktreeId> Worktrees)
{
    /// <summary>When it merged or closed; set only on the answer a card's merge check keeps (issue 6811).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? At { get; init; }
}
