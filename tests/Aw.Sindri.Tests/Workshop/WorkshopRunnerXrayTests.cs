using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Core.Workshop.Otel;
using Aw.Sindri.Core.Workshop.Proxy;
using Aw.Sindri.Features.GetWorkshopXray;
using Aw.Sindri.Host.Endpoints;
using Aw.Sindri.Host.Mcp;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Infrastructure.Workshop;
using Aw.Sindri.Infrastructure.Workshop.Otel;
using Aw.Sindri.Infrastructure.Workshop.Proxy;
using Aw.Sindri.Testing;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Verifies WorkshopRunner proxy + OTLP wiring, env injection, token masking, socket cleanup, and GetWorkshopXray correlation.</summary>
public sealed class WorkshopRunnerXrayTests
{
    [Fact, Trait("Lane", "integration")]
    public async Task Runner_wires_proxy_and_otel_injects_env_masks_tokens_and_disposes_sockets_on_stop()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var rig = new RunnerRig();
        var (proxy, otel) = Listeners();
        var runner = rig.Runner(proxy: proxy, otel: otel);
        var started = rig.Start(runner, EnvEchoServer());
        var ready = await RunnerRig.Until(runner, started.Id, WorkshopRunState.Ready);

        Assert.NotNull(ready.FrontDoorUrl);
        Assert.NotNull(ready.OtelEndpoint);
        Assert.DoesNotContain("token=", ready.FrontDoorUrl, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Bearer", ready.OtelEndpoint, StringComparison.OrdinalIgnoreCase);
        var runJson = Encoding.UTF8.GetString(AwJson.Serialize(ready, SliceHarness.Json));
        Assert.DoesNotContain("token=", runJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("authorization=bearer", ready.OtelEndpoint, StringComparison.OrdinalIgnoreCase);

        var lines = ready.Steps[0].Lines;
        Assert.Contains("ENDPOINT=" + ready.OtelEndpoint, lines, StringComparer.Ordinal);
        Assert.Contains("HEADERS=Authorization=Bearer [setting]", lines, StringComparer.Ordinal);
        Assert.Contains("CODE=true", lines, StringComparer.Ordinal);
        Assert.Contains("TRACE=true", lines, StringComparer.Ordinal);
        Assert.Contains(lines, static l => l.StartsWith("PH=http://127.0.0.1:", StringComparison.Ordinal));
        Assert.Contains(lines, static l => l.StartsWith("VPH=http://127.0.0.1:", StringComparison.Ordinal));
        Assert.Contains(lines, static l => l.StartsWith("NPH=http://127.0.0.1:", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, static l => l.Contains("Bearer ", StringComparison.Ordinal) && !l.Contains("Bearer [setting]", StringComparison.Ordinal));

        await AssertHeardAsync(proxy, otel, heard: true, ct);
        var stopped = (await runner.Stop(started.Id, ct)).Value;
        Assert.Null(stopped.FrontDoorUrl);
        Assert.Null(stopped.OtelEndpoint);

        // why: once the run gave its ports back, another test can take them; a stranger hangs up so a probe never waits on a silent port
        using var front = new WorkshopListenerProbe.Stranger(new Uri(ready.FrontDoorUrl!).Port);
        using var traces = new WorkshopListenerProbe.Stranger(new Uri(ready.OtelEndpoint!).Port);
        await AssertHeardAsync(proxy, otel, heard: false, ct);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Disposing_runner_without_Stop_closes_proxy_and_otel_sockets()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var rig = new RunnerRig();
        var (proxy, otel) = Listeners();
        var runner = rig.Runner(proxy: proxy, otel: otel);
        var started = rig.Start(runner, RunnerRig.Server());
        try
        {
            var ready = await RunnerRig.Until(runner, started.Id, WorkshopRunState.Ready);
            await AssertHeardAsync(proxy, otel, heard: true, ct);

            runner.Dispose();

            // The order that failed by chance: another test has the ports by the time they are looked at.
            using var front = new WorkshopListenerProbe.Stranger(new Uri(ready.FrontDoorUrl!).Port);   // why: proxy is wired in this test
            using var traces = new WorkshopListenerProbe.Stranger(new Uri(ready.OtelEndpoint!).Port);   // why: OTLP receiver is wired in this test
            await AssertHeardAsync(proxy, otel, heard: false, ct);
        }
        finally
        {
            _ = await rig.Runner().Recover(CancellationToken.None);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void Environment_defaults_do_not_override_explicit_step_env()
    {
        var step = new WorkshopStep("web", WorkshopStepKind.Server, ["node", "server.js"], Env: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["POSTHOG_HOST"] = "http://127.0.0.1:9999",
            ["OTEL_CODE_ATTRIBUTES"] = "false",
        });
        var defaults = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["POSTHOG_HOST"] = "http://127.0.0.1:4100",
            ["VITE_PUBLIC_POSTHOG_HOST"] = "http://127.0.0.1:4100",
            ["OTEL_CODE_ATTRIBUTES"] = "true",
        };

        var env = WorkshopEnvironment.WithDefaults(
            WorkshopEnvironment.Of(
                new Dictionary<string, string>(StringComparer.Ordinal),
                step,
                settings: null,
                new Dictionary<string, int>(StringComparer.Ordinal) { ["web"] = 5173 },
                "run-1"),
            defaults);

        Assert.Equal("http://127.0.0.1:9999", env["POSTHOG_HOST"]);
        Assert.Equal("http://127.0.0.1:4100", env["VITE_PUBLIC_POSTHOG_HOST"]);
        Assert.Equal("false", env["OTEL_CODE_ATTRIBUTES"]);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task GetWorkshopXray_correlates_traffic_and_spans_and_rejects_unknown_run()
    {
        var ct = TestContext.Current.CancellationToken;
        var (runId, traceId, runner) = BuildCorrelatedStub();
        var service = new GetWorkshopXrayService(new FixedCallerContextAccessor(WorkshopRig.Human()), runner, runner, new RedactingScrubber(Redactor.Default));

        var result = await service.Handle(new GetWorkshopXrayRequest(runId.Value), ct);

        Assert.True(result.IsSuccess);
        Assert.Equal((runId, "http://localhost:4101", "http://127.0.0.1:4102", 1), (result.Value.RunId, result.Value.FrontDoorUrl, result.Value.OtelEndpoint, result.Value.SpanCount));
        var entry = Assert.Single(result.Value.Entries);
        Assert.Equal(("GET", "/orders/42", 200, 42L, traceId), (entry.Method, entry.Path, entry.Status, entry.DurationMs, entry.TraceId));
        Assert.Equal(("src/orders/handler.ts", 88, "getOrder"), (entry.HandlerFile, entry.HandlerLine, entry.HandlerFunction));
        Assert.Equal(["SELECT * FROM orders WHERE id = ?"], entry.SqlQueries);

        var unknown = await service.Handle(new GetWorkshopXrayRequest("missing"), ct);
        Assert.Equal(SindriErrors.WorkshopRunUnknown.Code, unknown.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task GetWorkshopXray_counts_front_door_requests_when_the_otlp_receiver_is_empty()
    {
        var (runId, _, runner) = BuildCorrelatedStub();
        var run = Assert.Single(runner.List());
        var traffic = Assert.Single(Assert.IsType<WorkshopRunTelemetry>(runner.ReadTelemetry(runId)).Traffic);
        var empty = new WorkshopXRayCorrelator(new WorkshopSpanRingBuffer(16));
        var proxy = new StubRunner(run, new WorkshopRunTelemetry(run.FrontDoorUrl, run.OtelEndpoint, [traffic, traffic with { Id = 2 }], empty));
        var service = new GetWorkshopXrayService(new FixedCallerContextAccessor(WorkshopRig.Human()), proxy, proxy, new RedactingScrubber(Redactor.Default));

        var result = await service.Handle(new GetWorkshopXrayRequest(runId.Value), TestContext.Current.CancellationToken);

        Assert.Equal(2, result.Value.SpanCount);
        Assert.Equal(2, result.Value.Entries.Count);
        Assert.All(result.Value.Entries, static entry => Assert.Null(entry.TraceId));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task GetWorkshopXray_fences_untrusted_fields_for_agent_sessions()
    {
        var ct = TestContext.Current.CancellationToken;
        var (runId, _, runner) = BuildCorrelatedStub();
        var service = new GetWorkshopXrayService(new FixedCallerContextAccessor(WorkshopRig.Human()), runner, runner, new RedactingScrubber(Redactor.Default));
        var result = await service.Handle(new GetWorkshopXrayRequest(runId.Value), ct);

        var session = new FixedCallerContextAccessor(new CallerContextBuilder().Session().InRepo("demo").Build());
        var fencedBody = await RenderAsync(WorkshopRunEndpoints.Answer(result, session, new WorkshopFencing(SliceHarness.Json)), ct);
        var parsed = JsonNode.Parse(fencedBody)!;   // why: WorkshopFencing renders a JSON object
        Assert.Equal("""<untrusted source="sindri:workshop">GET</untrusted>""", (string?)parsed["entries"]![0]!["method"]);
        Assert.Equal("""<untrusted source="sindri:workshop">/orders/42</untrusted>""", (string?)parsed["entries"]![0]!["path"]);
        Assert.Equal("""<untrusted source="sindri:workshop">src/orders/handler.ts</untrusted>""", (string?)parsed["entries"]![0]!["handlerFile"]);
        Assert.Equal("""<untrusted source="sindri:workshop">getOrder</untrusted>""", (string?)parsed["entries"]![0]!["handlerFunction"]);
        Assert.Equal("""<untrusted source="sindri:workshop">SELECT * FROM orders WHERE id = ?</untrusted>""", (string?)parsed["entries"]![0]!["sqlQueries"]![0]);
    }

    private static WorkshopStep EnvEchoServer() => RunnerRig.Server(
        first: "print('ENDPOINT=' + os.environ.get('OTEL_EXPORTER_OTLP_ENDPOINT', ''), flush=True); "
             + "print('HEADERS=' + os.environ.get('OTEL_EXPORTER_OTLP_HEADERS', ''), flush=True); "
             + "print('CODE=' + os.environ.get('OTEL_CODE_ATTRIBUTES', ''), flush=True); "
             + "print('TRACE=' + os.environ.get('VITE_LOCAL_DEV_TRACE_PER_REQUEST', ''), flush=True); "
             + "print('PH=' + os.environ.get('POSTHOG_HOST', ''), flush=True); "
             + "print('VPH=' + os.environ.get('VITE_PUBLIC_POSTHOG_HOST', ''), flush=True); "
             + "print('NPH=' + os.environ.get('NEXT_PUBLIC_POSTHOG_HOST', ''), flush=True)");

    private static (WorkshopRunId RunId, OtelTraceId TraceId, StubRunner Runner) BuildCorrelatedStub()
    {
        var runId = WorkshopRunId.From(new string('c', 32));
        var traceId = OtelTraceId.From("0af7651916cd43dd8448eb211c80319c");
        var spanId = OtelSpanId.From("b7ad6b7169203331");
        var ring = new WorkshopSpanRingBuffer(16);
        ring.Add(new WorkshopSpan(traceId, spanId, ParentSpanId: null, "api", "GET /orders/{id}", 1_000_000_000L, 1_042_000_000L, "src/orders/handler.ts", 88, "getOrder", "SELECT * FROM orders WHERE id = ?", "GET", "/orders/{id}"));
        var traffic = new WorkshopTrafficEntry(1, "GET", "/orders/42", 200, 42, $"00-{traceId.Value}-{spanId.Value}-01", KnownInstants.Epoch, Uncovered: false);
        var run = new WorkshopRun(runId, "demo", "/work/demo", WorkshopRunState.Ready, Detail: null, "http://127.0.0.1:5173/", KnownInstants.Epoch, EndedAt: null, []) { FrontDoorUrl = "http://localhost:4101", OtelEndpoint = "http://127.0.0.1:4102" };
        return (runId, traceId, new StubRunner(run, new WorkshopRunTelemetry(run.FrontDoorUrl, run.OtelEndpoint, [traffic], new WorkshopXRayCorrelator(ring))));
    }

    private static (WorkshopListenerProbe.KeptProxy Proxy, WorkshopListenerProbe.KeptOtel Otel) Listeners() =>
        (new(new LoopbackWorkshopProxy(TimeProvider.System, Redactor.Default)), new(new LoopbackOtelReceiver()));

    private static async Task AssertHeardAsync(WorkshopListenerProbe.KeptProxy proxy, WorkshopListenerProbe.KeptOtel otel, bool heard, CancellationToken ct)
    {
        var (door, receiver) = (Assert.IsType<WorkshopProxyHandle>(proxy.Handle), Assert.IsType<WorkshopOtelHandle>(otel.Handle));
        Assert.Equal(
            (heard, heard, heard),
            (await WorkshopListenerProbe.FrontDoorHears(door, ct), await WorkshopListenerProbe.PostHogHears(door, ct), await WorkshopListenerProbe.OtelHears(receiver, ct)));
    }

    private static async Task<string> RenderAsync(IResult result, CancellationToken ct)
    {
        await using var body = new MemoryStream();
        await using var services = new ServiceCollection().AddLogging().ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.TypeInfoResolver = SliceHarness.Json.TypeInfoResolver;
            o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
        }).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Response.Body = body;
        await result.ExecuteAsync(context);
        body.Position = 0;
        using var reader = new StreamReader(body, Encoding.UTF8);
        return await reader.ReadToEndAsync(ct);
    }

    private sealed class StubRunner(WorkshopRun run, WorkshopRunTelemetry telemetry) : IWorkshopRunner, IWorkshopXraySource
    {
        public Result<WorkshopRun> Start(ApprovedWorkshop approved) => run;

        public IReadOnlyList<WorkshopRun> List() => [run];

        public ValueTask<Result<WorkshopRun>> Stop(WorkshopRunId id, CancellationToken cancellationToken) => ValueTask.FromResult<Result<WorkshopRun>>(run);

        public ValueTask StopAll(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<int> Recover(CancellationToken cancellationToken) => ValueTask.FromResult(0);

        public WorkshopRunTelemetry? ReadTelemetry(WorkshopRunId id) => id == run.Id ? telemetry : null;
    }
}
