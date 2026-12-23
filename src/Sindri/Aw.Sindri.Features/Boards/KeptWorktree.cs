namespace Aw.Sindri.Features.Boards;

/// <summary>A worktree 'board_settle' left as it is.</summary>
/// <param name="Path">Its folder.</param>
/// <param name="Reason">Why it stays, naming the folder.</param>
internal sealed record KeptWorktree(string Path, string Reason);
