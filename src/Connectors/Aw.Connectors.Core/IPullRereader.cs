namespace Aw.Connectors.Core;

/// <summary>
/// A connector that can read named pull requests again whatever their change time (#4520): GitHub works out 'mergeable' lazily and a PR whose base moved keeps its change time, so the cursor never brings such a
/// PR back. The sync driver names the open PRs it holds with an unknown 'mergeable' or head branch, or facts over an hour old; each costs 3 to about 15 GitHub calls (the pull request, its file pages, its comments when it has any, its reviews).
/// </summary>
public interface IPullRereader
{
    /// <summary>Reads the pull requests named by <paramref name="keys"/> again.</summary>
    /// <param name="keys">Record keys ('github:pr/&lt;owner&gt;/&lt;name&gt;/&lt;number&gt;'); a key of a repo the connector doesn't list, or one that isn't a pull request key, is skipped.</param>
    /// <param name="cancellationToken">The caller's cancellation.</param>
    /// <returns>The records read, in the order of the keys, how many keys the read went through and the first error: a failed read does not stop the next key's, a rate limit ends the read with the ones read so far.</returns>
    public ValueTask<PullReread> Reread(IReadOnlyList<string> keys, CancellationToken cancellationToken);

    /// <summary>Reads the pull requests again, skipping the changed-paths read of a key whose head commit is still the one named in <paramref name="knownHeads"/> (#4645): paths change only with the head, so the caller keeps the stored ones.</summary>
    /// <param name="keys">Record keys, as above.</param>
    /// <param name="knownHeads">The stored head commit of each key that has one.</param>
    /// <param name="cancellationToken">The caller's cancellation.</param>
    /// <returns>As <see cref="Reread(IReadOnlyList{string}, CancellationToken)"/>; an item whose head matched has no path links.</returns>
    public ValueTask<PullReread> Reread(IReadOnlyList<string> keys, IReadOnlyDictionary<string, string> knownHeads, CancellationToken cancellationToken);
}
