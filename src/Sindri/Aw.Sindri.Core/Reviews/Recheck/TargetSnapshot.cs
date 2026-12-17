namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>
/// The target a read is about, taken before the first page and after the last. A read whose two snapshots differ is dropped.
/// A null field is unknown, and an unknown field always counts as changed: an unreadable diff can't prove the target held still.
/// </summary>
/// <param name="BaseTip">The base branch tip.</param>
/// <param name="MergeBase">The merge base, or null when unknown.</param>
/// <param name="Head">The head.</param>
/// <param name="DiffDigest">sha256 of the diff, or null when unknown.</param>
/// <param name="ScopeDigest">sha256 of the effective scope, or null when unknown.</param>
/// <param name="PolicyRevision">The readiness policy revision.</param>
public sealed record TargetSnapshot(string BaseTip, string? MergeBase, string Head, string? DiffDigest, string? ScopeDigest, int PolicyRevision)
{
    /// <summary>The fields that differ from <paramref name="after"/>, or are unknown on either side, in declaration order.</summary>
    /// <param name="after">The snapshot after the last page.</param>
    /// <returns>The changed field names; empty when the target held still.</returns>
    public IReadOnlyList<string> Changes(TargetSnapshot after)
    {
        ArgumentNullException.ThrowIfNull(after);
        var changed = new List<string>();
        Compare(changed, nameof(BaseTip), BaseTip, after.BaseTip);
        Compare(changed, nameof(MergeBase), MergeBase, after.MergeBase);
        Compare(changed, nameof(Head), Head, after.Head);
        Compare(changed, nameof(DiffDigest), DiffDigest, after.DiffDigest);
        Compare(changed, nameof(ScopeDigest), ScopeDigest, after.ScopeDigest);
        if (PolicyRevision != after.PolicyRevision)
        {
            changed.Add(nameof(PolicyRevision));
        }

        return changed;
    }

    private static void Compare(List<string> changed, string field, string? before, string? after)
    {
        if (before is null || after is null || !string.Equals(before, after, StringComparison.Ordinal))
        {
            changed.Add(field);
        }
    }
}
