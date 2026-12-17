namespace Aw.Sindri.Features.SweepWorktrees;

/// <summary>A worktree a sweep kept.</summary>
/// <param name="WorktreeId">Its id.</param>
/// <param name="Code">The SND code.</param>
/// <param name="Reason">Why.</param>
internal sealed record SweepSkip(string WorktreeId, string Code, string Reason);
