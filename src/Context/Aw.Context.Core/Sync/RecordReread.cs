using Aw.Kernel;

namespace Aw.Context.Core.Sync;

/// <summary>What <see cref="RecordFeed.Reread(IReadOnlyList{Sources.RecordKey}, CancellationToken)"/> read (#4520). The driver commits the records and moves the sync time of every key the feed went through without a record, so such a key is not first in the next pick.</summary>
/// <param name="Items">The records read.</param>
/// <param name="Asked">How many of the keys, from the first, the feed went through, answered or not; 0 for a feed that does not re-read.</param>
/// <param name="Failed">The error one of the reads ended with, the tick's code; null when none failed.</param>
public sealed record RecordReread(IReadOnlyList<RecordItem> Items, int Asked, Error? Failed)
{
    /// <summary>Nothing read and no key gone through: the answer of a feed that does not re-read.</summary>
    public static RecordReread None { get; } = new([], 0, Failed: null);
}
