using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>The owner marked a row done (home spec §5.4).</summary>
/// <param name="Id">The row.</param>
/// <param name="Version">The version after the write.</param>
/// <param name="At">When it was marked done, or null for the event's time.</param>
/// <param name="HeadSha">The PR head the owner saw, on a Done of a PR row (§5.4: a different head brings the row back); null on any other row and on events written before this field.</param>
public sealed record HomeRowDone(HomeRowId Id, long Version, DateTimeOffset? At, string? HeadSha = null);
