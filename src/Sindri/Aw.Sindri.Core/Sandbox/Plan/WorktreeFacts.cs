namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>
/// What the host found on disk about a launch's worktree, probed outside Core (which reads no file) and passed in as plain values. Every path here is a real path: a symlink along it was
/// resolved before it was compared.
/// </summary>
/// <param name="IsStandaloneClone">True when the worktree's '.git' is a folder of its own (a standalone clone), not a 'gitdir:' file pointing into the repo.</param>
/// <param name="VerifiedExternalRoot">The trusted folder outside the repo the worktree sits under ('&lt;repo&gt;.clove' or the repo's worktree root), or null when it sits under neither.</param>
/// <param name="GitdirName">The name of the worktree's own folder under '&lt;git&gt;/worktrees/', read from its '.git' file's 'gitdir:' line; null when there is none.</param>
public sealed record WorktreeFacts(bool IsStandaloneClone = false, string? VerifiedExternalRoot = null, string? GitdirName = null)
{
    /// <summary>No facts: a worktree inside the repo, named by its folder.</summary>
    public static WorktreeFacts None { get; } = new();
}
