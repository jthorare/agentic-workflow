using Aw.Kernel;

namespace Aw.Connectors.Core;

/// <summary>
/// A connector that can read named pull requests again whatever their change time (#4520): GitHub works out 'mergeable' lazily and a PR whose base moved keeps its change time, so the cursor never brings such a
/// PR back. The sync driver names the open PRs it holds with an unknown 'mergeable' or head branch, or facts over an hour old; each costs the reads a list pull makes for one PR (the pull request, its comments when the list read did not carry them, its reviews).
/// </summary>
public interface IPullRereader
{
    /// <summary>Reads the pull requests named by <paramref name="keys"/> again.</summary>
    /// <param name="keys">Record keys ('github:pr/&lt;owner&gt;/&lt;name&gt;/&lt;number&gt;'); a key of a repo the connector doesn't list, or one that isn't a pull request key, is skipped.</param>
    /// <param name="cancellationToken">The caller's cancellation.</param>
    /// <returns>The records read, in the order of the keys; a rate limit ends the read with the ones read so far. Its cursor is not used.</returns>
    public ValueTask<Result<ConnectorPage>> Reread(IReadOnlyList<string> keys, CancellationToken cancellationToken);
}
