namespace Aw.Sindri.Core.Workshop.Otel;

/// <summary>Port: correlates captured local OTLP spans into X-Ray trace views by W3C 'traceparent' or HTTP route.</summary>
public interface IWorkshopXRayCorrelator
{
    /// <summary>Correlates spans matching a W3C 'traceparent' header ('00-&lt;traceId&gt;-&lt;spanId&gt;-&lt;flags&gt;').</summary>
    /// <param name="traceParent">The raw W3C 'traceparent' header value.</param>
    /// <returns>The correlated trace, or null when unparseable or no spans match.</returns>
    public WorkshopXRayTrace? CorrelateTraceParent(string? traceParent);

    /// <summary>Correlates the most recent trace matching an HTTP method and route or concrete path.</summary>
    /// <param name="httpMethod">The HTTP method (for example 'GET').</param>
    /// <param name="httpRoute">The route template or request path (for example '/orders/42').</param>
    /// <returns>The correlated trace, or null when no spans match.</returns>
    public WorkshopXRayTrace? CorrelateRoute(string httpMethod, string httpRoute);

    /// <summary>Returns a chronological snapshot of the normalized spans currently held in the bounded ring buffer.</summary>
    /// <returns>The spans currently in memory.</returns>
    public IReadOnlyList<WorkshopSpan> SnapshotSpans();
}
