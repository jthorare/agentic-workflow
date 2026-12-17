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
    public IReadOnlyList<string> Moved(TargetSnapshot after) => throw new NotSupportedException("red: moved");

    /// <summary>The fields unknown (null) on either side, in declaration order: the read can't prove they held still.</summary>
    /// <param name="after">The snapshot after the last page.</param>
    /// <returns>The unknown field names; empty when every field is known.</returns>
    public IReadOnlyList<string> Unknown(TargetSnapshot after) => throw new NotSupportedException("red: unknown");
}
