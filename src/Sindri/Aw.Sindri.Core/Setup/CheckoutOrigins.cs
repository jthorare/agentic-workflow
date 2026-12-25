using System.Collections.Concurrent;

namespace Aw.Sindri.Core.Setup;

/// <summary>
/// The 'owner/name' of each checkout's origin, one per process: git is asked once per checkout, and a checkout with no usable origin is asked again after 30 seconds.
/// </summary>
/// <param name="tree">Reads a checkout's origin.</param>
/// <param name="clock">The read time.</param>
public sealed class CheckoutOrigins(IRepoScanTree tree, TimeProvider clock)
{
    private static readonly TimeSpan _askAgain = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<string, (string? Repo, DateTimeOffset Until)> _repos = new(StringComparer.Ordinal);

    /// <summary>The 'owner/name' of one checkout's origin.</summary>
    /// <param name="checkout">A main checkout's path.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>'owner/name', or null when it has no usable origin.</returns>
    public async ValueTask<string?> Of(string checkout, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (_repos.TryGetValue(checkout, out var kept) && now < kept.Until)
        {
            return kept.Repo;
        }

        var repo = RepoScanRules.Origin(await tree.Origin(checkout, cancellationToken).ConfigureAwait(false))?.Slug;
        _repos[checkout] = (repo, repo is null ? now + _askAgain : DateTimeOffset.MaxValue);
        return repo;
    }
}
