namespace Aw.Sindri.Ui.Api.Worktrees;

/// <summary>A worktree a sweep kept.</summary>
/// <param name="WorktreeId">Its id.</param>
/// <param name="Code">The SND code ('SND-WT-004' for one that turned dirty).</param>
/// <param name="Reason">Why.</param>
internal sealed record SweepSkipView(string WorktreeId, string Code, string Reason);
