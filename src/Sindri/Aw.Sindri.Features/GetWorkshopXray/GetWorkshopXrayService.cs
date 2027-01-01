using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Core.Workshop.Otel;
using Aw.Sindri.Core.Workshop.Proxy;

namespace Aw.Sindri.Features.GetWorkshopXray;

/// <summary>
/// Reads and correlates a workshop run's reverse-proxy traffic and local OTLP spans for the X-Ray overlay.
/// Ported from Clawban, blood/workshop/xray.blood and blood/screens/workshop/screen.blood at 5abd7ff898fedcd195e856a6b92bd5ffcd26a1a0. See NOTICE.md.
/// </summary>
internal sealed class GetWorkshopXrayService(
    ICallerContextAccessor callers,
    IWorkshopRunner runner,
    IWorkshopXraySource xray,
    ITextScrubber scrubber) : IService<GetWorkshopXrayRequest, GetWorkshopXrayResponse>
{
    public ValueTask<Result<GetWorkshopXrayResponse>> Handle(GetWorkshopXrayRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.Refusal(callers, "reading a repo's app") is { } refused)
        {
            return ValueTask.FromResult<Result<GetWorkshopXrayResponse>>(refused);
        }

        var run = runner.List().FirstOrDefault(r => string.Equals(r.Id.Value, request.Run, StringComparison.Ordinal));
        if (run is null)
        {
            return ValueTask.FromResult<Result<GetWorkshopXrayResponse>>(
                SindriErrors.WorkshopRunUnknown.With("Sindri knows no such run since it started (sindri workshop status)"));
        }

        return ValueTask.FromResult<Result<GetWorkshopXrayResponse>>(Build(run, xray.ReadTelemetry(run.Id)));
    }

    private GetWorkshopXrayResponse Build(WorkshopRun run, WorkshopRunTelemetry? telemetry)
    {
        if (telemetry is null)
        {
            return new GetWorkshopXrayResponse(run.Id, run.FrontDoorUrl, run.OtelEndpoint, SpanCount: 0, []);
        }

        var spans = telemetry.Correlator?.SnapshotSpans() ?? [];
        var entries = telemetry.Traffic.Count > 0
            ? CorrelateTraffic(telemetry.Traffic, telemetry.Correlator)
            : CorrelateSpansOnly(spans, telemetry.Correlator);
        // A proxy-only run has one timed HTTP operation per request. Never count it again alongside OTLP spans.
        var spanCount = spans.Count == 0 ? telemetry.Traffic.Count : spans.Count;
        return new GetWorkshopXrayResponse(run.Id, telemetry.FrontDoorUrl, telemetry.OtelEndpoint, spanCount, entries);
    }

    private List<WorkshopXrayEntry> CorrelateTraffic(IReadOnlyList<WorkshopTrafficEntry> traffic, IWorkshopXRayCorrelator? correlator)
    {
        var entries = new List<WorkshopXrayEntry>(traffic.Count);
        for (var i = traffic.Count - 1; i >= 0; i--)
        {
            var item = traffic[i];
            var trace = correlator?.CorrelateTraceParent(item.Traceparent)
                ?? correlator?.CorrelateRoute(item.Method, item.Path);
            entries.Add(ToEntry(item, trace));
        }

        return entries;
    }

    private List<WorkshopXrayEntry> CorrelateSpansOnly(IReadOnlyList<WorkshopSpan> spans, IWorkshopXRayCorrelator? correlator)
    {
        if (correlator is null || spans.Count == 0)
        {
            return [];
        }

        var seen = new HashSet<OtelTraceId>();
        var entries = new List<WorkshopXrayEntry>();
        for (var i = spans.Count - 1; i >= 0; i--)
        {
            var span = spans[i];
            if (!seen.Add(span.TraceId))
            {
                continue;
            }

            var trace = correlator.CorrelateTraceParent($"00-{span.TraceId.Value}-{span.SpanId.Value}-01");
            if (trace is not null)
            {
                entries.Add(FromTraceOnly(trace));
            }
        }

        return entries;
    }

    private WorkshopXrayEntry ToEntry(WorkshopTrafficEntry traffic, WorkshopXRayTrace? trace)
    {
        var handler = FindHandlerSpan(trace?.Spans);
        return new WorkshopXrayEntry(
            scrubber.Scrub(traffic.Method),
            scrubber.Scrub(traffic.Path),
            traffic.Status,
            traffic.DurationMs,
            trace?.TraceId,
            ScrubOptional(handler?.CodeFilePath),
            handler?.CodeLineNumber is > 0 ? handler.CodeLineNumber : null,
            ScrubOptional(handler?.CodeFunctionName),
            ScrubSql(trace?.SqlQueries));
    }

    private WorkshopXrayEntry FromTraceOnly(WorkshopXRayTrace trace)
    {
        var handler = FindHandlerSpan(trace.Spans);
        return new WorkshopXrayEntry(
            scrubber.Scrub(string.IsNullOrWhiteSpace(trace.HttpMethod) ? "TRACE" : trace.HttpMethod.Trim()),
            scrubber.Scrub(string.IsNullOrWhiteSpace(trace.HttpRoute) ? "/" : trace.HttpRoute.Trim()),
            Status: 0,
            (long)Math.Round(trace.TotalDurationMs, MidpointRounding.AwayFromZero),
            trace.TraceId,
            ScrubOptional(handler?.CodeFilePath),
            handler?.CodeLineNumber is > 0 ? handler.CodeLineNumber : null,
            ScrubOptional(handler?.CodeFunctionName),
            ScrubSql(trace.SqlQueries));
    }

    private static WorkshopSpan? FindHandlerSpan(IReadOnlyList<WorkshopSpan>? spans) =>
        spans is null
            ? null
            : spans.FirstOrDefault(static s => !string.IsNullOrWhiteSpace(s.CodeFilePath))
              ?? spans.FirstOrDefault(static s => !string.IsNullOrWhiteSpace(s.CodeFunctionName));

    private string? ScrubOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : scrubber.Scrub(value.Trim());

    private List<string> ScrubSql(IReadOnlyList<string>? queries) =>
        queries is null ? [] : [.. queries.Where(static q => !string.IsNullOrWhiteSpace(q)).Select(scrubber.Scrub)];
}
