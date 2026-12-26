using Aw.Kernel;

namespace Aw.Sindri.Core.Launch;

/// <summary>Reads a PR's head on a checkout's origin: the same ref a PR-scoped launch fetches, so what it says is what the next review will read.</summary>
public interface IPrHead
{
    /// <summary>Reads the head of PR <paramref name="number"/> and whether it holds <paramref name="commit"/>'s change.</summary>
    /// <param name="repoPath">The checkout.</param>
    /// <param name="number">The PR number.</param>
    /// <param name="commit">The commit looked for.</param>
    /// <param name="cancellationToken">Cancels the git calls.</param>
    /// <returns>The head and whether it holds the commit's change; SND-SKILL-008 when origin can't be read.</returns>
    public ValueTask<Result<PrHeadState>> Read(string repoPath, int number, string commit, CancellationToken cancellationToken);

    /// <summary>Brings the head of PR <paramref name="number"/> and its base branch into the checkout, so a session with no network can read both. It moves no local branch.</summary>
    /// <param name="repoPath">The checkout.</param>
    /// <param name="number">The PR number.</param>
    /// <param name="commit">The head commit the forge names.</param>
    /// <param name="baseBranch">The base branch; after the call 'origin/&lt;base&gt;' is current.</param>
    /// <param name="cancellationToken">Cancels the git calls.</param>
    /// <returns>The files the commit changes against 'origin/&lt;base&gt;'; SND-SKILL-008 when origin can't be read or no longer has the commit.</returns>
    public ValueTask<Result<IReadOnlyList<string>>> Fetch(string repoPath, int number, string commit, string baseBranch, CancellationToken cancellationToken);
}
