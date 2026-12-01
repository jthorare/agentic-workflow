using Aw.Kernel;

namespace Aw.Connectors.Core;

/// <summary>What <see cref="IPullRereader.Reread(IReadOnlyList{string}, CancellationToken)"/> read (#4520): the caller moves the sync time of every key the connector went through, answered or not, so a key with no record never stays first in its pick.</summary>
/// <param name="Items">The records read, in the order of the keys.</param>
/// <param name="Asked">How many of the keys, from the first, the connector went through: all of them unless a rate limit stopped the read. A skipped key and a key whose read failed count.</param>
/// <param name="Failed">The first read that failed, or the rate limit that stopped the read; null when every read answered.</param>
public sealed record PullReread(IReadOnlyList<ConnectorItem> Items, int Asked, Error? Failed);
