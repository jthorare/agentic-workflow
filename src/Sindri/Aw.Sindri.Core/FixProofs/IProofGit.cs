namespace Aw.Sindri.Core.FixProofs;

/// <summary>Checks the origin of a checkout and prepares isolated proof checkouts.</summary>
public interface IProofGit
{
    /// <summary>Finds the current commit and any reason to doubt that it belongs to the repository.</summary>
    /// <param name="root">The registered repository.</param>
    /// <param name="worktree">The checkout whose commit is checked.</param>
    /// <param name="cancellationToken">Cancels the Git calls.</param>
    /// <returns>The commit, if readable, and a reason when ownership is uncertain.</returns>
    public ValueTask<(string? Commit, string? Doubt)> Origin(string root, string worktree, CancellationToken cancellationToken);

    /// <summary>Checks out a commit in a private local clone with Git hooks disabled.</summary>
    /// <param name="repo">The registered repository.</param>
    /// <param name="commit">The full commit ID.</param>
    /// <param name="folder">The private destination.</param>
    /// <param name="cancellationToken">Cancels the Git calls.</param>
    /// <returns>Whether the checkout succeeded.</returns>
    public bool Checkout(string repo, string commit, string folder, CancellationToken cancellationToken);
}
