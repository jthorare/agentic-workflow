namespace Aw.Context.Core.Linear;

/// <summary>How the last read of one part went. The stored rows are always the ones of the last read that succeeded.</summary>
/// <param name="Part">The part.</param>
/// <param name="SyncedAt">When the part was last read whole; null when never.</param>
/// <param name="Code">The error code of the last read when it failed ('SND-CONTEXT-010'); null when it succeeded or none ran.</param>
public sealed record LinearLookupPartState(LinearLookupPart Part, DateTimeOffset? SyncedAt, string? Code);
