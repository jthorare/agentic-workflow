using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;

namespace Aw.Context.Features.SyncSources;

/// <summary>What a pull request re-read keeps from the stored record when the head commit did not move (#4645): the known 'mergeable' through a null, and the changed paths a feed may have skipped.</summary>
internal static class RereadKeeps
{
    private const string PathPrefix = "path:";

    /// <summary>The stored head commit of each key that has one.</summary>
    /// <param name="stored">The stored records of the due keys.</param>
    /// <returns>The heads by key.</returns>
    internal static Dictionary<RecordKey, string> Heads(IReadOnlyDictionary<RecordKey, StoredRecord> stored) =>
        stored.Select(static p => (p.Key, Head: p.Value.Pull?.HeadSha)).Where(static p => p.Head is { Length: > 0 }).ToDictionary(static p => p.Key, static p => p.Head ?? string.Empty);

    /// <summary>Gives each item that has the stored head the stored 'mergeable' (when it came back null) and the stored path links (when it came back with none).</summary>
    /// <param name="items">The records the feed read.</param>
    /// <param name="stored">The stored records of the due keys.</param>
    /// <returns>The items; one with a new head, or with no stored record, as read.</returns>
    internal static List<RecordItem> Apply(IReadOnlyList<RecordItem> items, IReadOnlyDictionary<RecordKey, StoredRecord> stored) =>
        [.. items.Select(item => stored.TryGetValue(item.Key, out var old) ? Keep(item, old) : item)];

    private static RecordItem Keep(RecordItem item, StoredRecord old)
    {
        if (item.Pull is not { HeadSha: { Length: > 0 } head } pull || old.Pull is not { } before || !string.Equals(head, before.HeadSha, StringComparison.Ordinal))
        {
            return item;
        }

        var mergeable = pull.Mergeable ?? before.Mergeable;   // a null while GitHub recomputes says nothing about this head
        var links = item.Links.Any(IsPath) ? item.Links : [.. item.Links, .. old.Links.Where(IsPath)];
        return item with { Pull = pull with { Mergeable = mergeable }, Links = links };
    }

    private static bool IsPath(RecordLink link) => link.Kind == RecordLinkKind.Touches && link.ToRef.StartsWith(PathPrefix, StringComparison.Ordinal);
}
