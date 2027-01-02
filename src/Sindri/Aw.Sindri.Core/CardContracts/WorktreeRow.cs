using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>
/// A worktree Sindri tracks (views.db 0018 'view_worktrees'), keyed by its id, folded from the 'worktree.*' events. <paramref name="Reclaimable"/> turns true when its PR closed
/// ('board.pr.closed'); the worktree sweep removes only reclaimable worktrees, and only clean ones.
/// </summary>
/// <param name="Id">The worktree's id.</param>
/// <param name="Repo">The repo (owner/name).</param>
/// <param name="Path">The worktree's folder on this box.</param>
/// <param name="Branch">Its branch.</param>
/// <param name="Session">The session that holds it, or null.</param>
/// <param name="Card">The board card it serves, or null.</param>
/// <param name="PrimaryPr">The PR it is bound to ('owner/name#42'), or null.</param>
/// <param name="Reclaimable">Whether its PR closed, so a clean sweep may remove it.</param>
/// <param name="CreatedAt">When it was tracked.</param>
public sealed record WorktreeRow(WorktreeId Id, string Repo, string Path, string Branch, SessionId? Session, BoardCardId? Card, string? PrimaryPr, bool Reclaimable, DateTimeOffset CreatedAt);
