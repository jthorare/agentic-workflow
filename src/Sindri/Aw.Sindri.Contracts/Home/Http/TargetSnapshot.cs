namespace Aw.Sindri.Contracts.Home.Http;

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
public sealed record TargetSnapshot(string BaseTip, string? MergeBase, string Head, string? DiffDigest, string? ScopeDigest, int PolicyRevision);
