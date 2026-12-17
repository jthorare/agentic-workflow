using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>Sindri started tracking a worktree.</summary>
/// <param name="Worktree">Its id.</param>
/// <param name="Repo">The repo (owner/name).</param>
/// <param name="Path">Its folder on this box.</param>
/// <param name="Branch">Its branch.</param>
/// <param name="Session">The session that holds it, or null.</param>
/// <param name="Card">The board card it serves, or null.</param>
/// <param name="PrimaryPr">The PR it is bound to ('owner/name#42'), or null.</param>
public sealed record WorktreeTracked(WorktreeId Worktree, string Repo, string Path, string Branch, SessionId? Session, BoardCardId? Card, string? PrimaryPr);
