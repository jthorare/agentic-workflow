namespace Aw.Sindri.Core.Forge;

/// <summary>Reads local branches of a checkout (issue 6266): what a push would send, read by Sindri and never taken from an agent's report. Read-only.</summary>
public interface IBranchTips
{
    /// <summary>Reads the commit a local branch of a checkout points at.</summary>
    /// <param name="checkout">The checkout's folder, from the profile.</param>
    /// <param name="branch">The branch name, without 'refs/heads/'.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The full commit id, or null when the checkout has no such branch or can't be read.</returns>
    public ValueTask<string?> Tip(string checkout, string branch, CancellationToken cancellationToken);

    /// <summary>Reads the branch a checkout is on (issue 6750): an agent may leave the branch its worktree started on. A checkout that can't be read, or one on no branch, has none.</summary>
    /// <param name="checkout">The checkout's folder.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The branch name without 'refs/heads/', or null.</returns>
    public ValueTask<string?> Current(string checkout, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);

    /// <summary>Reads the commit that origin's branch had when the checkout last pushed or fetched it (issue 5696).</summary>
    /// <param name="checkout">The checkout's folder.</param>
    /// <param name="branch">The remote's branch name, without 'refs/remotes/origin/'.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The full commit id, or null when the checkout knows no such branch or can't be read.</returns>
    public ValueTask<string?> Pushed(string checkout, string branch, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);

    /// <summary>Whether a commit contains another one in its history.</summary>
    /// <param name="checkout">The checkout's folder.</param>
    /// <param name="tip">The newer commit.</param>
    /// <param name="ancestor">The commit it has to contain.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when it does; false when it doesn't, when the checkout lacks one of them, or when git can't say.</returns>
    public ValueTask<bool> Contains(string checkout, string tip, string ancestor, CancellationToken cancellationToken);

    /// <summary>Whether a branch of the checkout's remote 'origin', as the checkout last saw it, already holds a commit. A step that made no commit ends on such a commit.</summary>
    /// <param name="checkout">The checkout's folder.</param>
    /// <param name="sha">The commit.</param>
    /// <param name="branch">The remote's branch name, without 'refs/remotes/origin/'.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when it does; false when it doesn't, when the checkout doesn't know that branch, or when git can't say.</returns>
    public ValueTask<bool> OnRemoteBranch(string checkout, string sha, string branch, CancellationToken cancellationToken);
}
