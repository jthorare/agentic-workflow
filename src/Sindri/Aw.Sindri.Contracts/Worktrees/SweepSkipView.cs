namespace Aw.Sindri.Contracts.Worktrees;

/// <summary>A worktree a sweep kept.</summary>
/// <param name="WorktreeId">Its id.</param>
/// <param name="Code">The SND code ('SND-WT-004' for one that turned dirty).</param>
/// <param name="Reason">Why.</param>
public sealed record SweepSkipView(string WorktreeId, string Code, string Reason)
{
    /// <inheritdoc />
    public override string ToString() => "SweepSkipView(hidden)";
}
