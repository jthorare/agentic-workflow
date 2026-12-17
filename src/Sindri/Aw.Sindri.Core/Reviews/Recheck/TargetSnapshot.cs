namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>
/// The target a read is about, taken before the first page and after the last. A read whose two snapshots differ is dropped.
/// A null field is unknown. Unknown is not moved: re-reading can't make an unreadable diff readable, so an unknown field is
/// recorded as a hold, never read again in a loop.
/// </summary>
/// <param name="BaseTip">The base branch tip.</param>
/// <param name="MergeBase">The merge base, or null when unknown.</param>
/// <param name="Head">The head.</param>
/// <param name="DiffDigest">sha256 of the diff, or null when unknown.</param>
/// <param name="ScopeDigest">sha256 of the effective scope, or null when unknown.</param>
/// <param name="PolicyRevision">The readiness policy revision.</param>
public sealed record TargetSnapshot(string BaseTip, string? MergeBase, string Head, string? DiffDigest, string? ScopeDigest, int PolicyRevision)
{
    /// <summary>The fields known on both sides whose values differ, in declaration order: the target moved.</summary>
    /// <param name="after">The snapshot after the last page.</param>
    /// <returns>The moved field names; empty when nothing known moved.</returns>
    public IReadOnlyList<string> Moved(TargetSnapshot after) => Fields(after, static (b, a) => b is not null && a is not null && !string.Equals(b, a, StringComparison.Ordinal), policyMoved: true);

    /// <summary>The fields unknown (null) on either side, in declaration order: the read can't prove they held still.</summary>
    /// <param name="after">The snapshot after the last page.</param>
    /// <returns>The unknown field names; empty when every field is known.</returns>
    public IReadOnlyList<string> Unknown(TargetSnapshot after) => Fields(after, static (b, a) => b is null || a is null, policyMoved: false);

    private List<string> Fields(TargetSnapshot after, Func<string?, string?, bool> hit, bool policyMoved)
    {
        ArgumentNullException.ThrowIfNull(after);
        var fields = new List<string>();
        Add(fields, nameof(BaseTip), hit(BaseTip, after.BaseTip));
        Add(fields, nameof(MergeBase), hit(MergeBase, after.MergeBase));
        Add(fields, nameof(Head), hit(Head, after.Head));
        Add(fields, nameof(DiffDigest), hit(DiffDigest, after.DiffDigest));
        Add(fields, nameof(ScopeDigest), hit(ScopeDigest, after.ScopeDigest));
        Add(fields, nameof(PolicyRevision), policyMoved && PolicyRevision != after.PolicyRevision);
        return fields;
    }

    private static void Add(List<string> fields, string field, bool hit)
    {
        if (hit)
        {
            fields.Add(field);
        }
    }
}
