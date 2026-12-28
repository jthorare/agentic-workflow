using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.SweepWorktrees;

/// <summary>What a sweep found.</summary>
/// <param name="Applied">True when it removed them.</param>
/// <param name="Reclaimed">The clean, merged worktrees (removed when applied).</param>
/// <param name="Skipped">The worktrees it kept, with why: ignored files worth keeping or, for an apply, changes (SND-WT-004) or a failure.</param>
internal sealed record SweepWorktreesResponse(bool Applied, IReadOnlyList<WorktreeView> Reclaimed, IReadOnlyList<SweepSkip> Skipped);
