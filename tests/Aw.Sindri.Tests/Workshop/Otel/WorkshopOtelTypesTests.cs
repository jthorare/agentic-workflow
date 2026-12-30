using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Workshop.Otel;

namespace Aw.Sindri.Tests.Workshop.Otel;

public sealed class WorkshopOtelTypesTests
{
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(OtelTestJsonContext.Default);

    [Fact, Trait("Lane", "unit")]
    public void Typed_ids_validate_w3c_hex_and_round_trip_json()
    {
        var traceId = OtelTraceId.From("4bf92f3577b34da6a3ce929d0e0e4736");
        var spanId = OtelSpanId.From("00f067aa0ba902b7");

        Assert.False(OtelTraceId.TryFrom("00000000000000000000000000000000", out _));
        Assert.False(OtelTraceId.TryFrom("not-hex", out _));
        Assert.False(OtelSpanId.TryFrom("0000000000000000", out _));
        Assert.False(OtelSpanId.TryFrom("short", out _));
        Assert.True(OtelTraceId.TryNormalize("4BF92F3577B34DA6A3CE929D0E0E4736", out var upperTrace));
        Assert.Equal(traceId, upperTrace);

        var traceRoundTrip = AwJson.Deserialize<OtelTraceId>(AwJson.Serialize(traceId, _json), _json);
        var spanRoundTrip = AwJson.Deserialize<OtelSpanId>(AwJson.Serialize(spanId, _json), _json);
        Assert.Equal(traceId, traceRoundTrip.Value);
        Assert.Equal(spanId, spanRoundTrip.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public void W3CTraceParent_parses_valid_headers_and_rejects_malformed_or_zero_ids()
    {
        Assert.True(W3CTraceParent.TryParse("00-4BF92F3577B34DA6A3CE929D0E0E4736-00F067AA0BA902B7-01", out var parsed));
        Assert.Equal("4bf92f3577b34da6a3ce929d0e0e4736", parsed.TraceId.Value);
        Assert.Equal("00f067aa0ba902b7", parsed.ParentSpanId.Value);
        Assert.Equal("01", parsed.TraceFlags);
        Assert.Equal("00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01", parsed.Format());

        Assert.False(W3CTraceParent.TryParse(null, out _));
        Assert.False(W3CTraceParent.TryParse("ff-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01", out _));
        Assert.False(W3CTraceParent.TryParse("00-00000000000000000000000000000000-00f067aa0ba902b7-01", out _));
        Assert.False(W3CTraceParent.TryParse("00-4bf92f3577b34da6a3ce929d0e0e4736-0000000000000000-01", out _));
        Assert.False(W3CTraceParent.TryParse("00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01-extra", out _));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task WorkshopOtelHandle_exposes_otel_env_vars_and_disposes_once()
    {
        var disposed = 0;
        var correlator = new EmptyCorrelator();
        var handle = new WorkshopOtelHandle(43180, "tok_demo_secret", correlator, () =>
        {
            disposed++;
            return ValueTask.CompletedTask;
        });

        Assert.Equal("http://127.0.0.1:43180", handle.Endpoint);
        Assert.Equal("tok_demo_secret", handle.Token);

        var env = handle.EnvironmentVariables();
        Assert.Equal("http://127.0.0.1:43180", env["OTEL_EXPORTER_OTLP_ENDPOINT"]);
        Assert.Equal("http/json", env["OTEL_EXPORTER_OTLP_PROTOCOL"]);
        Assert.Equal("authorization=Bearer tok_demo_secret", env["OTEL_EXPORTER_OTLP_HEADERS"]);

        await handle.DisposeAsync();
        await handle.DisposeAsync();
        Assert.Equal(1, disposed);
    }

    [Fact, Trait("Lane", "unit")]
    public void WorkshopSpan_formats_handler_location_and_computes_duration()
    {
        var span = new WorkshopSpan(
            OtelTraceId.From("4bf92f3577b34da6a3ce929d0e0e4736"),
            OtelSpanId.From("00f067aa0ba902b7"),
            ParentSpanId: null,
            "api-demo",
            "GET /orders/:id",
            1_700_000_000_000_000_000L,
            1_700_000_000_012_500_000L,
            "src/orders/getOrder.ts",
            42,
            "getOrder",
            "SELECT * FROM orders WHERE id = ?",
            "GET",
            "/orders/:id");

        Assert.Equal("src/orders/getOrder.ts:42:getOrder", span.HandlerLocation());
        Assert.Equal(12.5, span.DurationMs, precision: 3);
    }

    private sealed class EmptyCorrelator : IWorkshopXRayCorrelator
    {
        public WorkshopXRayTrace? CorrelateTraceParent(string? traceParent) => null;

        public WorkshopXRayTrace? CorrelateRoute(string httpMethod, string httpRoute) => null;

        public IReadOnlyList<WorkshopSpan> SnapshotSpans() => [];
    }
}
