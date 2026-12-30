namespace Aw.Sindri.Core.Workshop.Otel;

/// <summary>An X-Ray correlated trace view assembled from captured local OTLP spans.</summary>
/// <param name="TraceId">The W3C trace identifier.</param>
/// <param name="ServiceName">The primary service name for the trace.</param>
/// <param name="HttpMethod">Optional HTTP method of the entry span.</param>
/// <param name="HttpRoute">Optional HTTP route or path of the entry span.</param>
/// <param name="HandlerLocation">Optional formatted handler location ('file:line:function').</param>
/// <param name="SqlQueries">Pre-ring normalized SQL statements executed during the trace, in chronological order.</param>
/// <param name="Spans">All captured spans for this trace, ordered chronologically.</param>
/// <param name="TotalDurationMs">End-to-end trace duration in milliseconds.</param>
public sealed record WorkshopXRayTrace(
    OtelTraceId TraceId,
    string ServiceName,
    string? HttpMethod,
    string? HttpRoute,
    string? HandlerLocation,
    IReadOnlyList<string> SqlQueries,
    IReadOnlyList<WorkshopSpan> Spans,
    double TotalDurationMs)
{
    /// <summary>Builds the parent-child span forest from <see cref="Spans"/>.</summary>
    /// <returns>Root span nodes with nested children in chronological order.</returns>
    public IReadOnlyList<WorkshopSpanNode> BuildSpanTree()
    {
        if (Spans.Count == 0)
        {
            return [];
        }

        var (roots, children) = IndexSpans(Spans);
        var visited = new HashSet<OtelSpanId>();
        var nodes = new List<WorkshopSpanNode>();
        AppendUnvisited(roots, children, visited, nodes);
        AppendUnvisited(Spans, children, visited, nodes);
        return nodes;
    }

    private static (List<WorkshopSpan> Roots, Dictionary<OtelSpanId, List<WorkshopSpan>> Children) IndexSpans(IReadOnlyList<WorkshopSpan> spans)
    {
        var byId = new HashSet<OtelSpanId>();
        foreach (var span in spans)
        {
            _ = byId.Add(span.SpanId);
        }

        var roots = new List<WorkshopSpan>();
        var children = new Dictionary<OtelSpanId, List<WorkshopSpan>>();
        foreach (var span in spans)
        {
            if (span.ParentSpanId is { } parent && parent != span.SpanId && byId.Contains(parent))
            {
                AddChild(children, parent, span);
            }
            else
            {
                roots.Add(span);
            }
        }

        return (roots, children);
    }

    private static void AppendUnvisited(
        IReadOnlyList<WorkshopSpan> candidates,
        Dictionary<OtelSpanId, List<WorkshopSpan>> children,
        HashSet<OtelSpanId> visited,
        List<WorkshopSpanNode> target)
    {
        foreach (var span in candidates)
        {
            if (!visited.Contains(span.SpanId))
            {
                target.Add(ToNode(span, children, visited));
            }
        }
    }

    private static void AddChild(Dictionary<OtelSpanId, List<WorkshopSpan>> children, OtelSpanId parent, WorkshopSpan child)
    {
        if (!children.TryGetValue(parent, out var list))
        {
            list = [];
            children[parent] = list;
        }

        list.Add(child);
    }

    private static WorkshopSpanNode ToNode(WorkshopSpan span, Dictionary<OtelSpanId, List<WorkshopSpan>> children, HashSet<OtelSpanId> visited)
    {
        _ = visited.Add(span.SpanId);
        if (!children.TryGetValue(span.SpanId, out var list))
        {
            return new WorkshopSpanNode(span, []);
        }

        var childNodes = new List<WorkshopSpanNode>();
        foreach (var child in list)
        {
            if (!visited.Contains(child.SpanId))
            {
                childNodes.Add(ToNode(child, children, visited));
            }
        }

        return new WorkshopSpanNode(span, childNodes);
    }
}
