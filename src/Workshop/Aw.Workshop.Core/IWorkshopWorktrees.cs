using Aw.Kernel;

namespace Aw.Workshop.Core;

/// <summary>Resolves a checkout the caller can use for a Workshop run.</summary>
public interface IWorkshopWorktrees
{
    /// <summary>Checks caller access and resolves the checkout against registered repositories.</summary>
    /// <param name="repo">The repository name, if specified.</param>
    /// <param name="worktree">An absolute checkout path or a directory inside it, if specified.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The approved target or the reason access failed.</returns>
    public ValueTask<Result<WorkshopTarget>> Find(string? repo, string? worktree, CancellationToken cancellationToken);
}
