using Aw.Sindri.Contracts.Home;

namespace Aw.Sindri.Contracts;

/// <summary>GET /sindri/home (home spec §8): a page of the rows that need the owner, each group in ranked order.</summary>
/// <param name="AsOf">How fresh the views are.</param>
/// <param name="Counts">How many rows each bucket holds over the whole view.</param>
/// <param name="NeedsYou">The page's needs-you rows.</param>
/// <param name="Moving">The page's moving rows.</param>
/// <param name="Cursor">The id to send as 'after' for the next page, or null at the end.</param>
/// <param name="Degraded">What makes the page less than whole; empty when nothing does.</param>
/// <param name="Sources">Every source Home reads and how its last read went; null from a Sindri older than issue 5250.</param>
public sealed record HomeView(
    AsOfView AsOf,
    HomeCountsView Counts,
    IReadOnlyList<HomeRowView> NeedsYou,
    IReadOnlyList<HomeRowView> Moving,
    string? Cursor,
    IReadOnlyList<HomeDegradedView> Degraded,
    IReadOnlyList<HomeSourceHealthView>? Sources = null);
