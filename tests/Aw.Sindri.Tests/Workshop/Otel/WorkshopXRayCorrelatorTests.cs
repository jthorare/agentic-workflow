using System.Globalization;
using Aw.Sindri.Core.Workshop.Otel;
using Aw.Sindri.Infrastructure.Workshop.Otel;

namespace Aw.Sindri.Tests.Workshop.Otel;

public sealed class WorkshopXRayCorrelatorTests
{
    private const string TraceA = "4bf92f3577b34da6a3ce929d0e0e4736";
    private const string TraceB = "a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6";

    [Fact, Trait("Lane", "unit")]
    public void Ring_buffer_evicts_oldest_spans_past_capacity()
    {
        var ring = new WorkshopSpanRingBuffer(capacity: 3);
        for (var i = 1; i <= 5; i++)
        {
            ring.Add(MakeSpan(TraceA, i.ToString("x16", CultureInfo.InvariantCulture), parentSpanId: null, "span-" + i.ToString(CultureInfo.InvariantCulture), i * 1_000_000L, (i + 1) * 1_000_000L));
        }

        var snapshot = ring.Snapshot();
        Assert.Equal(3, ring.Count);
        Assert.Equal(["span-3", "span-4", "span-5"], [.. snapshot.Select(static s => s.Name)]);
    }

    [Fact, Trait("Lane", "unit")]
    public void CorrelateTraceParent_builds_handler_sql_and_span_tree()
    {
        var ring = new WorkshopSpanRingBuffer();
        var rootId = "1111111111111111";
        var dbId = "2222222222222222";
        ring.Add(MakeSpan(TraceA, rootId, parentSpanId: null, "GET /orders/:id", 10_000_000L, 45_000_000L,
            file: "src/orders/handler.ts", line: 88, fn: "getOrder", method: "GET", route: "/orders/:id"));
        ring.Add(MakeSpan(TraceA, dbId, rootId, "pg.query", 15_000_000L, 35_000_000L,
            sql: "SELECT * FROM orders WHERE id = ?"));
        ring.Add(MakeSpan(TraceB, "3333333333333333", parentSpanId: null, "GET /health", 50_000_000L, 52_000_000L,
            method: "GET", route: "/health"));

        var correlator = new WorkshopXRayCorrelator(ring);
        var trace = correlator.CorrelateTraceParent($"00-{TraceA}-{rootId}-01");

        Assert.NotNull(trace);
        Assert.Equal(OtelTraceId.From(TraceA), trace.TraceId);
        Assert.Equal("api-demo", trace.ServiceName);
        Assert.Equal("GET", trace.HttpMethod);
        Assert.Equal("/orders/:id", trace.HttpRoute);
        Assert.Equal("src/orders/handler.ts:88:getOrder", trace.HandlerLocation);
        Assert.Equal(["SELECT * FROM orders WHERE id = ?"], trace.SqlQueries);
        Assert.Equal(35.0, trace.TotalDurationMs, precision: 3);

        var root = Assert.Single(trace.BuildSpanTree());
        Assert.Equal(OtelSpanId.From(rootId), root.Span.SpanId);
        var child = Assert.Single(root.Children);
        Assert.Equal(OtelSpanId.From(dbId), child.Span.SpanId);
    }

    [Fact, Trait("Lane", "unit")]
    public void CorrelateRoute_matches_exact_and_parameterized_routes_picking_newest()
    {
        var ring = new WorkshopSpanRingBuffer();
        ring.Add(MakeSpan(TraceA, "1111111111111111", parentSpanId: null, "GET /orders/:id", 1_000_000L, 5_000_000L,
            file: "src/orders/old.ts", line: 10, fn: "oldHandler", method: "GET", route: "/orders/:id"));
        ring.Add(MakeSpan(TraceB, "2222222222222222", parentSpanId: null, "GET /orders/:id", 10_000_000L, 20_000_000L,
            file: "src/orders/new.ts", line: 24, fn: "newHandler", method: "GET", route: "/orders/:id"));

        var correlator = new WorkshopXRayCorrelator(ring);
        var byConcretePath = correlator.CorrelateRoute("GET", "/orders/99?expand=items");
        var missing = correlator.CorrelateRoute("DELETE", "/orders/99");

        Assert.NotNull(byConcretePath);
        Assert.Equal(OtelTraceId.From(TraceB), byConcretePath.TraceId);
        Assert.Equal("src/orders/new.ts:24:newHandler", byConcretePath.HandlerLocation);
        Assert.Null(missing);
    }

    private static WorkshopSpan MakeSpan(
        string traceId,
        string spanId,
        string? parentSpanId,
        string name,
        long startNano,
        long endNano,
        string? file = null,
        int? line = null,
        string? fn = null,
        string? sql = null,
        string? method = null,
        string? route = null) => new(
            OtelTraceId.From(traceId),
            OtelSpanId.From(spanId),
            parentSpanId is null ? null : OtelSpanId.From(parentSpanId),
            "api-demo",
            name,
            startNano,
            endNano,
            file,
            line,
            fn,
            sql,
            method,
            route);
}
