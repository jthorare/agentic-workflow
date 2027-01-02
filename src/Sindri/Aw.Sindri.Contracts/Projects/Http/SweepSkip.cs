namespace Aw.Sindri.Contracts.Projects.Http;

/// <summary>A worktree a sweep kept.</summary>
/// <param name="WorktreeId">Its id.</param>
/// <param name="Code">The SND code.</param>
/// <param name="Reason">Why.</param>
public sealed record SweepSkip(string WorktreeId, string Code, string Reason)
{
    /// <inheritdoc />
    public override string ToString() => "SweepSkip(hidden)";
}
