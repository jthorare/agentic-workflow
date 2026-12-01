using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Home;

/// <summary>A done row a collector pass brings back; it becomes one 'home.row.revived' event (home spec §5.4).</summary>
/// <param name="Id">The row.</param>
/// <param name="Version">The row's version after the write.</param>
public sealed record HomeRevival(HomeRowId Id, long Version);
