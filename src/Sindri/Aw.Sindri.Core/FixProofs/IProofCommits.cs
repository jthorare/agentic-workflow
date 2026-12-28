namespace Aw.Sindri.Core.FixProofs;

/// <summary>Port: the commits a proof compares. Reads only.</summary>
public interface IProofCommits
{
    /// <summary>The full id of a commit.</summary>
    /// <param name="checkout">A checkout of the repo.</param>
    /// <param name="commit">A commit id, whole or its first characters, or 'HEAD'.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The id, or null when the checkout doesn't have it.</returns>
    public ValueTask<string?> Find(string checkout, string commit, CancellationToken cancellationToken);

    /// <summary>The commit where a branch left another one.</summary>
    /// <param name="checkout">A checkout of the repo.</param>
    /// <param name="commit">The branch's commit.</param>
    /// <param name="other">The other branch's commit: a full id, never a name.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The id, or null when git can't say.</returns>
    public ValueTask<string?> Start(string checkout, string commit, string other, CancellationToken cancellationToken);

    /// <summary>Whether <paramref name="newer"/> has <paramref name="older"/> in its history.</summary>
    /// <param name="checkout">A checkout of the repo.</param>
    /// <param name="newer">The newer commit.</param>
    /// <param name="older">The older one.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when it does.</returns>
    public ValueTask<bool> Follows(string checkout, string newer, string older, CancellationToken cancellationToken);
}
