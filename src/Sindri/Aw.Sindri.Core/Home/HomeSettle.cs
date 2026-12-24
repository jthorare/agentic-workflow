using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Home;

/// <summary>A state move a collector pass asks for on one row (issue 5250): answered rows become done, reopened rows open again.</summary>
/// <param name="Id">The row.</param>
/// <param name="Version">The version after the move.</param>
/// <param name="At">When the pass saw it.</param>
public sealed record HomeSettle(HomeRowId Id, long Version, DateTimeOffset At);
