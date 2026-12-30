namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>Observed DOM, HTTP route, and timing state captured for one Multiverse branch world.</summary>
/// <param name="OrderCount">Observed primary entity or order count (for example 2 orders vs 1 order).</param>
/// <param name="RouteCounts">Request count per normalized route key (for example POST /api/orders).</param>
/// <param name="RouteStatuses">Last observed HTTP status code per normalized route key.</param>
/// <param name="RenderedText">Primary visible DOM summary text.</param>
/// <param name="DurationMs">Observed total response duration in milliseconds.</param>
/// <param name="MobileCollapsed">True when the world collapsed into a mobile layout.</param>
public sealed record WorldTelemetrySnapshot(
    int OrderCount,
    IReadOnlyDictionary<string, int> RouteCounts,
    IReadOnlyDictionary<string, int> RouteStatuses,
    string RenderedText = "",
    double DurationMs = 0.0,
    bool MobileCollapsed = false)
{
    /// <summary>Empty telemetry snapshot prior to any replay.</summary>
    public static WorldTelemetrySnapshot Empty { get; } = new(
        0,
        new Dictionary<string, int>(StringComparer.Ordinal),
        new Dictionary<string, int>(StringComparer.Ordinal));
}
