using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Home;

/// <summary>A snoozed row the wake sweep brings back; it becomes one 'home.row.woke' event (home spec §5.3).</summary>
/// <param name="Id">The row.</param>
/// <param name="Version">The row's version after the write.</param>
public sealed record HomeWaking(HomeRowId Id, long Version);
