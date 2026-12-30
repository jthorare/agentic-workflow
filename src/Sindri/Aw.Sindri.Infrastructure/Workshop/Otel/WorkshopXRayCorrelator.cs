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
        _ = _ring.Capacity;
        _ = traceParent;
        throw new NotSupportedException("red: CorrelateTraceParent not yet implemented");
    }

    public WorkshopXRayTrace? CorrelateRoute(string httpMethod, string httpRoute)
    {
        _ = _ring.Capacity;
        _ = httpMethod;
        _ = httpRoute;
        throw new NotSupportedException("red: CorrelateRoute not yet implemented");
    }

    public IReadOnlyList<WorkshopSpan> SnapshotSpans() => _ring.Snapshot();
}
