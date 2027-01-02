namespace Aw.Sindri.Core.Worktrees;

/// <summary>Port: the .NET build output of a worktree, which the next build makes again (issue 7651). It is the SDK's own folders in 'artifacts/' and nothing else there: people keep logs and screenshots beside them.</summary>
public interface IBuildOutput
{
    /// <summary>Whether the worktree holds .NET build output.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <returns>True when it does; false for a tree that was never built, and for an 'artifacts' that is a link.</returns>
    public bool Has(string path);

    /// <summary>Deletes the build output. The caller has checked that nobody works in the tree.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <param name="cancellationToken">Cancels the git calls; the delete goes on to its end.</param>
    /// <returns>True when it is gone; false when git tracks a file in 'artifacts/' or does not ignore it, or when the delete failed.</returns>
    public ValueTask<bool> Delete(string path, CancellationToken cancellationToken);
}
