using Aw.Sindri.Core.Workshop.Otel;

namespace Aw.Sindri.Infrastructure.Workshop.Otel;

/// <summary>Correlates spans in a <see cref="WorkshopSpanRingBuffer"/> by W3C 'traceparent' or HTTP '(method, route)'.</summary>
internal sealed class WorkshopXRayCorrelator : IWorkshopXRayCorrelator
{
    private readonly WorkshopSpanRingBuffer _ring;

    internal WorkshopXRayCorrelator(WorkshopSpanRingBuffer ring)
    {
        ArgumentNullException.ThrowIfNull(ring);
        _ring = ring;
    }

    public WorkshopXRayTrace? CorrelateTraceParent(string? traceParent)
    {
        if (!W3CTraceParent.TryParse(traceParent, out var parsed))
        {
            return null;
        }

        return BuildTrace(_ring.Snapshot(), parsed.TraceId);
    }

    public WorkshopXRayTrace? CorrelateRoute(string httpMethod, string httpRoute)
    {
        if (string.IsNullOrWhiteSpace(httpMethod) || string.IsNullOrWhiteSpace(httpRoute))
        {
            return null;
        }

        var method = httpMethod.Trim().ToUpperInvariant();
        var route = NormalizeRoute(httpRoute);
        var snapshot = _ring.Snapshot();
        var matched = FindNewestRouteMatch(snapshot, method, route, allowTemplates: false)
            ?? FindNewestRouteMatch(snapshot, method, route, allowTemplates: true);

        return matched is { } traceId ? BuildTrace(snapshot, traceId) : null;
    }

    public IReadOnlyList<WorkshopSpan> SnapshotSpans() => _ring.Snapshot();

    private static OtelTraceId? FindNewestRouteMatch(IReadOnlyList<WorkshopSpan> snapshot, string method, string route, bool allowTemplates)
    {
        for (var i = snapshot.Count - 1; i >= 0; i--)
        {
            var span = snapshot[i];
            if (!string.Equals(span.HttpMethod, method, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(span.HttpRoute))
            {
                continue;
            }

            var candidate = NormalizeRoute(span.HttpRoute);
            if (allowTemplates ? MatchesTemplate(candidate, route) : string.Equals(candidate, route, StringComparison.Ordinal))
            {
                return span.TraceId;
            }
        }

        return null;
    }

    private static WorkshopXRayTrace? BuildTrace(IReadOnlyList<WorkshopSpan> snapshot, OtelTraceId traceId)
    {
        List<WorkshopSpan> matched = [.. snapshot
            .Where(s => s.TraceId == traceId)
            .OrderBy(static s => s.StartUnixNano)
            .ThenBy(static s => s.EndUnixNano)
            .ThenBy(static s => s.SpanId.Value, StringComparer.Ordinal)];

        if (matched.Count == 0)
        {
            return null;
        }

        var entry = matched.FirstOrDefault(static s => s.ParentSpanId is null) ?? matched[0];
        var service = FirstNonBlank(entry.ServiceName, matched.Select(static s => s.ServiceName)) ?? "unknown";
        var method = FirstNonBlank(entry.HttpMethod, matched.Select(static s => s.HttpMethod));
        var route = FirstNonBlank(entry.HttpRoute, matched.Select(static s => s.HttpRoute));
        var handler = FindHandlerLocation(matched);
        List<string> sql = [.. matched.Select(static s => s.NormalizedSql).OfType<string>().Where(static q => !string.IsNullOrWhiteSpace(q))];

        return new WorkshopXRayTrace(traceId, service, method, route, handler, sql, matched, ComputeTotalDurationMs(matched));
    }

    private static string? FindHandlerLocation(IReadOnlyList<WorkshopSpan> spans)
    {
        foreach (var span in spans)
        {
            if (!string.IsNullOrWhiteSpace(span.CodeFilePath) && span.HandlerLocation() is { } fileLocation)
            {
                return fileLocation;
            }
        }

        foreach (var span in spans)
        {
            if (span.HandlerLocation() is { } location)
            {
                return location;
            }
        }

        return null;
    }

    private static double ComputeTotalDurationMs(IReadOnlyList<WorkshopSpan> spans)
    {
        var minStart = long.MaxValue;
        var maxEnd = 0L;
        foreach (var span in spans)
        {
            if (span.StartUnixNano <= 0 || span.EndUnixNano < span.StartUnixNano)
            {
                continue;
            }

            if (span.StartUnixNano < minStart)
            {
                minStart = span.StartUnixNano;
            }

            if (span.EndUnixNano > maxEnd)
            {
                maxEnd = span.EndUnixNano;
            }
        }

        return minStart == long.MaxValue || maxEnd <= minStart ? 0.0 : (maxEnd - minStart) / 1_000_000.0;
    }

    private static string? FirstNonBlank(string? preferred, IEnumerable<string?> candidates) =>
        !string.IsNullOrWhiteSpace(preferred)
            ? preferred.Trim()
            : candidates.FirstOrDefault(static c => !string.IsNullOrWhiteSpace(c))?.Trim();

    private static string NormalizeRoute(string route)
    {
        var trimmed = route.Trim();
        var cut = trimmed.IndexOfAny(['?', '#']);
        var path = cut < 0 ? trimmed : trimmed[..cut];
        return path.Length > 1 ? path.TrimEnd('/') : path;
    }

    private static bool MatchesTemplate(string template, string concrete)
    {
        var templateParts = template.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var concreteParts = concrete.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (templateParts.Length != concreteParts.Length)
        {
            return false;
        }

        for (var i = 0; i < templateParts.Length; i++)
        {
            if (!SegmentMatches(templateParts[i], concreteParts[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool SegmentMatches(string templatePart, string concretePart) =>
        string.Equals(templatePart, concretePart, StringComparison.Ordinal)
        || templatePart.StartsWith(':')
        || string.Equals(templatePart, "*", StringComparison.Ordinal)
        || (templatePart.StartsWith('{') && templatePart.EndsWith('}'));
}
