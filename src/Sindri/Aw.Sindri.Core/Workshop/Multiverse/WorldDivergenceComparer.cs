using System.Globalization;

namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>Pure deterministic divergence comparison between the Master Driver world and a candidate world.</summary>
public static class WorldDivergenceComparer
{
    /// <summary>Compares <paramref name="candidate"/> against <paramref name="master"/> across orders, HTTP routes, DOM text, and timing.</summary>
    /// <param name="master">Current Master Driver world.</param>
    /// <param name="candidate">Candidate branch world.</param>
    /// <returns>The computed divergence summary.</returns>
    public static WorldDivergence Compare(MultiverseWorld master, MultiverseWorld candidate)
    {
        ArgumentNullException.ThrowIfNull(master);
        ArgumentNullException.ThrowIfNull(candidate);

        var routeDiffs = CompareRoutes(master.Telemetry, candidate.Telemetry);
        var domDiffs = CompareDom(master.Telemetry, candidate.Telemetry);
        var timingDelta = Math.Round(candidate.Telemetry.DurationMs - master.Telemetry.DurationMs, 2, MidpointRounding.AwayFromZero);
        var orderDiffers = master.Telemetry.OrderCount != candidate.Telemetry.OrderCount;
        var diverged = orderDiffers || routeDiffs.Count > 0 || domDiffs.Count > 0;
        var headline = BuildHeadline(master.Telemetry, candidate.Telemetry, routeDiffs, domDiffs, diverged);

        return new WorldDivergence(candidate.Id, candidate.Branch, diverged, headline, routeDiffs, domDiffs, timingDelta);
    }

    private static List<RouteDivergence> CompareRoutes(WorldTelemetrySnapshot master, WorldTelemetrySnapshot candidate)
    {
        var keys = master.RouteCounts.Keys
            .Concat(candidate.RouteCounts.Keys)
            .Concat(master.RouteStatuses.Keys)
            .Concat(candidate.RouteStatuses.Keys)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

        List<RouteDivergence> diffs = [];
        foreach (var key in keys)
        {
            _ = master.RouteCounts.TryGetValue(key, out var masterCount);
            _ = candidate.RouteCounts.TryGetValue(key, out var candidateCount);
            _ = master.RouteStatuses.TryGetValue(key, out var masterStatus);
            _ = candidate.RouteStatuses.TryGetValue(key, out var candidateStatus);
            if (masterCount != candidateCount || masterStatus != candidateStatus)
            {
                diffs.Add(new RouteDivergence(key, masterCount, candidateCount, masterStatus, candidateStatus));
            }
        }

        return diffs;
    }

    private static List<string> CompareDom(WorldTelemetrySnapshot master, WorldTelemetrySnapshot candidate)
    {
        List<string> diffs = [];
        if (master.OrderCount != candidate.OrderCount)
        {
            diffs.Add(FormatOrderDelta(candidate.OrderCount, master.OrderCount));
        }

        if (!string.Equals(master.RenderedText, candidate.RenderedText, StringComparison.Ordinal))
        {
            diffs.Add($"DOM text differs: '{candidate.RenderedText}' vs '{master.RenderedText}'");
        }

        if (master.MobileCollapsed != candidate.MobileCollapsed)
        {
            diffs.Add(candidate.MobileCollapsed ? "Candidate collapsed to mobile layout" : "Master collapsed to mobile layout");
        }

        return diffs;
    }

    private static string BuildHeadline(
        WorldTelemetrySnapshot master,
        WorldTelemetrySnapshot candidate,
        List<RouteDivergence> routeDiffs,
        List<string> domDiffs,
        bool diverged)
    {
        if (!diverged)
        {
            return "Matched";
        }

        if (master.OrderCount != candidate.OrderCount)
        {
            return FormatOrderDelta(candidate.OrderCount, master.OrderCount);
        }

        if (routeDiffs.Count > 0)
        {
            var first = routeDiffs[0];
            return first.CandidateCount != first.MasterCount
                ? string.Create(CultureInfo.InvariantCulture, $"{first.RouteKey}: {first.CandidateCount} vs {first.MasterCount}")
                : string.Create(CultureInfo.InvariantCulture, $"{first.RouteKey}: status {first.CandidateStatus} vs {first.MasterStatus}");
        }

        return domDiffs[0];
    }

    private static string FormatOrderDelta(int candidateOrders, int masterOrders)
    {
        var candidateLabel = candidateOrders == 1 ? "1 order" : string.Create(CultureInfo.InvariantCulture, $"{candidateOrders} orders");
        var masterLabel = masterOrders == 1 ? "1 order" : string.Create(CultureInfo.InvariantCulture, $"{masterOrders} orders");
        return $"{candidateLabel} vs {masterLabel}";
    }
}
