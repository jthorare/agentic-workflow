using Aw.Kernel;

namespace Aw.Sindri.Core.Launch;

/// <summary>Reads a PR's head on a checkout's origin: the same ref a PR-scoped launch fetches, so what it says is what the next review will read.</summary>
public interface IPrHead
{
    /// <summary>Reads the head of PR <paramref name="number"/> and whether it holds <paramref name="commit"/>'s change.</summary>
    /// <param name="repoPath">The checkout.</param>
    /// <param name="number">The PR number.</param>
    /// <param name="commit">The commit looked for.</param>
    /// <param name="since">Where the fix started, so a rebased or squashed fix is still recognised; null when unknown.</param>
    /// <param name="cancellationToken">Cancels the git calls.</param>
    /// <returns>The head and whether it holds the commit's change; SND-SKILL-008 when origin can't be read.</returns>
    public ValueTask<Result<PrHeadState>> Read(string repoPath, int number, string commit, string? since, CancellationToken cancellationToken);
}
