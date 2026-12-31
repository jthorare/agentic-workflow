using Aw.Workshop.Core;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Aw.Kernel;
using Aw.Workshop.Core.HttpSurface;
using Aw.Workshop.Infrastructure;
using Aw.Workshop.Infrastructure.HttpSurface;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Workshop.Tests;

/// <summary>Unit and integration tests for the non-web HTTP surface runner, Owned-only duplicate webhook gating, JSON-path extraction, and the 4 synthetic gauntlet fixtures.</summary>
public sealed class HttpSurfaceTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task Execute_with_zero_webviews_records_exchange_and_extracts_json_paths()
    {
        var transport = new StubTransport(new HttpSurfaceReply(200, 12.5, """{"ok":true,"orders_count":3,"items":[{"sku":"widget-1"}],"note":null}""", "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01"));
        var runner = new HttpSurfaceRunner(transport);
        var target = HttpSurfaceTarget.Create("http://127.0.0.1:4100", frontDoorPort: 4100, authToken: "tok-demo").Value;

        var result = await runner.Execute(target, new HttpSurfaceRequest("POST", "/webhooks/order", """{"event_key":"evt-1"}"""), TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, runner.WebViewsSpawned);
        var exchange = Assert.Single(result.Value);
        Assert.False(exchange.IsDuplicateCopy);
        Assert.Equal("3", runner.InspectJsonPath(exchange, "$.orders_count").Value.Value);
        Assert.Equal("widget-1", runner.InspectJsonPath(exchange, "json:$.items[0].sku").Value.Value);
        Assert.Equal("1", runner.InspectJsonPath(exchange, "$.items.length").Value.Value);
        Assert.Equal(WorkshopErrors.WorkshopJsonPathNotFound.Code, runner.InspectJsonPath(exchange, "$.missing").Error.Code);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(HttpTrustTier.Foreign)]
    [InlineData(HttpTrustTier.Preview)]
    public async Task Execute_refuses_duplicate_webhook_on_foreign_and_preview_targets(HttpTrustTier tier)
    {
        var transport = new StubTransport(new HttpSurfaceReply(200, 1.0, "{}"));
        var runner = new HttpSurfaceRunner(transport);
        var target = new HttpSurfaceTarget("https://preview.acme.example", tier);

        var result = await runner.Execute(target, new HttpSurfaceRequest("POST", "/webhooks/order", "{}", DuplicateCopies: 1), TestContext.Current.CancellationToken);

        Assert.True(result.IsError);
        Assert.Equal(WorkshopErrors.WorkshopDuplicateRefused.Code, result.Error.Code);
        Assert.Equal(0, transport.Calls);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Execute_and_replay_duplicate_webhook_on_owned_target_sends_exact_copies()
    {
        var transport = new StubTransport(
            new HttpSurfaceReply(200, 2.0, """{"orders_count":1,"duplicate":false}"""),
            new HttpSurfaceReply(200, 2.5, """{"orders_count":2,"duplicate":true}"""),
            new HttpSurfaceReply(200, 3.0, """{"orders_count":3,"duplicate":true}"""),
            new HttpSurfaceReply(200, 3.5, """{"orders_count":4,"duplicate":true}"""));
        var runner = new HttpSurfaceRunner(transport);
        var target = HttpSurfaceTarget.Create("http://localhost:4200", frontDoorPort: 4200, authToken: "tok-owned").Value;

        var first = await runner.Execute(target, new HttpSurfaceRequest("POST", "/webhooks/order", """{"event_key":"e1"}""", DuplicateCopies: 1), TestContext.Current.CancellationToken);
        var replayed = await runner.Replay(target, first.Value[0], duplicateCopies: 1, TestContext.Current.CancellationToken);

        Assert.True(first.IsSuccess);
        Assert.Equal(2, first.Value.Count);
        Assert.False(first.Value[0].IsDuplicateCopy);
        Assert.True(first.Value[1].IsDuplicateCopy);
        Assert.True(replayed.IsSuccess);
        Assert.Equal(2, replayed.Value.Count);
        Assert.Equal(4, runner.SnapshotExchanges().Count);
    }

    [Fact, Trait("Lane", "unit")]
    public void Target_classification_marks_loopback_with_token_as_owned_and_rejects_bad_schemes()
    {
        var owned = HttpSurfaceTarget.Create("http://127.0.0.1:4300/api", frontDoorPort: 4300, authToken: "secret-tok");
        var missingToken = HttpSurfaceTarget.Create("http://127.0.0.1:4300", frontDoorPort: 4300, authToken: null);
        var preview = HttpSurfaceTarget.Create("https://staging.acme.example", previewHosts: ["staging.acme.example"]);
        var invalid = HttpSurfaceTarget.Create("ftp://acme.example");

        Assert.Equal(HttpTrustTier.Owned, owned.Value.Tier);
        Assert.Equal("secret-tok", owned.Value.AuthToken);
        Assert.Equal(HttpTrustTier.Foreign, missingToken.Value.Tier);
        Assert.Null(missingToken.Value.AuthToken);
        Assert.Equal(HttpTrustTier.Preview, preview.Value.Tier);
        Assert.Null(preview.Value.AuthToken);
        Assert.Equal(WorkshopErrors.WorkshopHttpInvalid.Code, invalid.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void Target_clears_auth_token_on_non_owned_and_rejects_userinfo_and_forbidden_headers()
    {
        var foreignWithToken = HttpSurfaceTarget.Create("https://external.acme.example", frontDoorPort: 4300, authToken: "must-strip").Value;
        var previewWithToken = HttpSurfaceTarget.Create("https://preview.acme.example", frontDoorPort: 4300, authToken: "must-strip", previewHosts: ["preview.acme.example"]).Value;
        var urlWithUserInfo = string.Concat("http://", "alice", ":", "redacted", "@127.0.0.1:4300");
        var withUserInfo = HttpSurfaceTarget.Create(urlWithUserInfo, frontDoorPort: 4300, authToken: "tok");

        Assert.Equal(HttpTrustTier.Foreign, foreignWithToken.Tier);
        Assert.Null(foreignWithToken.AuthToken);
        Assert.Equal(0, foreignWithToken.FrontDoorPort);
        Assert.Equal(HttpTrustTier.Preview, previewWithToken.Tier);
        Assert.Null(previewWithToken.AuthToken);
        Assert.Equal(WorkshopErrors.WorkshopHttpInvalid.Code, withUserInfo.Error.Code);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("Host", "evil.example")]
    [InlineData("X-Sindri-Workshop-Token", "spoofed-token")]
    public async Task Runner_and_transport_refuse_caller_supplied_host_or_workshop_token_headers(string header, string value)
    {
        var ct = TestContext.Current.CancellationToken;
        var target = HttpSurfaceTarget.Create("http://127.0.0.1:4300", frontDoorPort: 4300, authToken: "real-tok").Value;
        var request = new HttpSurfaceRequest("GET", "/health", Headers: new Dictionary<string, string>(StringComparer.Ordinal) { [header] = value });
        var stub = new StubTransport(new HttpSurfaceReply(200, 1.0, "{}"));
        var runner = new HttpSurfaceRunner(stub);
        using var transport = new LoopbackHttpSurfaceTransport(new FakeTimeProvider());

        var runnerResult = await runner.Execute(target, request, ct);
        var transportResult = await transport.Send(target, request, ct);

        Assert.Equal(WorkshopErrors.WorkshopHttpInvalid.Code, runnerResult.Error.Code);
        Assert.Equal(0, stub.Calls);
        Assert.Equal(WorkshopErrors.WorkshopHttpInvalid.Code, transportResult.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void Ip_guard_blocks_metadata_private_and_non_owned_loopback_and_enforces_owned_loopback_only()
    {
        Assert.True(HttpSurfaceIpGuard.IsPermitted(IPAddress.Loopback, ownedLoopbackOnly: true));
        Assert.True(HttpSurfaceIpGuard.IsPermitted(IPAddress.IPv6Loopback, ownedLoopbackOnly: true));
        Assert.False(HttpSurfaceIpGuard.IsPermitted(IPAddress.Parse("93.184.216.34"), ownedLoopbackOnly: true));
        Assert.False(HttpSurfaceIpGuard.IsPermitted(IPAddress.Parse("169.254.169.254"), ownedLoopbackOnly: false));
        Assert.False(HttpSurfaceIpGuard.IsPermitted(IPAddress.Parse("10.0.0.1"), ownedLoopbackOnly: false));
        Assert.False(HttpSurfaceIpGuard.IsPermitted(IPAddress.Parse("172.16.5.1"), ownedLoopbackOnly: false));
        Assert.False(HttpSurfaceIpGuard.IsPermitted(IPAddress.Parse("192.168.1.1"), ownedLoopbackOnly: false));
        Assert.False(HttpSurfaceIpGuard.IsPermitted(IPAddress.Parse("100.64.0.1"), ownedLoopbackOnly: false));
        Assert.False(HttpSurfaceIpGuard.IsPermitted(IPAddress.Parse("0.0.0.0"), ownedLoopbackOnly: false));
        Assert.False(HttpSurfaceIpGuard.IsPermitted(IPAddress.Parse("::ffff:169.254.169.254"), ownedLoopbackOnly: false));
        Assert.False(HttpSurfaceIpGuard.IsPermitted(IPAddress.Parse("fe80::1"), ownedLoopbackOnly: false));
        Assert.False(HttpSurfaceIpGuard.IsPermitted(IPAddress.Parse("fc00::1"), ownedLoopbackOnly: false));
        Assert.False(HttpSurfaceIpGuard.IsPermitted(IPAddress.Loopback, ownedLoopbackOnly: false));
        Assert.True(HttpSurfaceIpGuard.IsPermitted(IPAddress.Parse("93.184.216.34"), ownedLoopbackOnly: false));
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task Transport_blocks_non_owned_loopback_ssrf_and_never_sends_auth_token_to_foreign()
    {
        var ct = TestContext.Current.CancellationToken;
        var port = FreeLoopbackPort();
        using var transport = new LoopbackHttpSurfaceTransport(new FakeTimeProvider());
        var handConstructedForeign = new HttpSurfaceTarget(
            string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}"),
            HttpTrustTier.Foreign,
            FrontDoorPort: port,
            AuthToken: "leaked-token");

        var blocked = await transport.Send(handConstructedForeign, new HttpSurfaceRequest("GET", "/health"), ct);

        Assert.True(blocked.IsError);
        Assert.Equal(WorkshopErrors.WorkshopHttpInvalid.Code, blocked.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void Workshop_error_codes_do_not_collide_with_main_draft_codes()
    {
        Assert.Equal("SND-WORKSHOP-009", WorkshopErrors.WorkshopNothingToDraft.Code);
        Assert.Equal("SND-WORKSHOP-010", WorkshopErrors.WorkshopFileExists.Code);
        Assert.Equal("SND-WORKSHOP-011", WorkshopErrors.WorkshopDuplicateRefused.Code);
        Assert.Equal("SND-WORKSHOP-018", WorkshopErrors.WorkshopAgentReadDisabled.Code);
        Assert.Equal("SND-WORKSHOP-021", WorkshopErrors.WorkshopInvalidArgument.Code);
        var duplicates = WorkshopErrors.All.GroupBy(static e => e.Code, StringComparer.Ordinal).Where(static g => g.Skip(1).Any()).ToList();
        Assert.Empty(duplicates);
    }

    [Fact, Trait("Lane", "unit")]
    public void Surface_archetypes_report_explicit_capability_gaps_without_silent_skips()
    {
        var httpReport = SurfaceArchetypes.Evaluate(new CapabilityInput(HttpSurfaceKind.Http, HasHttpRoutes: true, HasBrowserUi: false, HasOtel: true));
        var workerReport = SurfaceArchetypes.Evaluate(new CapabilityInput(HttpSurfaceKind.WorkerNone));

        Assert.False(httpReport.WebViewsRequired);
        Assert.False(httpReport.BrowserChaosSupported);
        Assert.True(httpReport.HttpWebhookSupported);
        Assert.Contains(httpReport.Gaps, g => g.Capability == "dom.xray");
        Assert.Contains(httpReport.Gaps, g => g.Capability == "browser.chaos");
        Assert.Contains(workerReport.Gaps, g => g.Capability == "surface.http");
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Gauntlet_fixtures_all_four_classify_statically_with_valid_recipes()
    {
        var root = FindGauntletRoot();
        var files = new FileWorkshopFiles();
        var ct = TestContext.Current.CancellationToken;

        var (spaLabel, spaKind, _) = GauntletFixtureInspector.Inspect(Path.Combine(root, "spa-demo"));
        var (ssrLabel, ssrKind, _) = GauntletFixtureInspector.Inspect(Path.Combine(root, "ssr-demo"));
        var (_, apiKind, apiReport) = GauntletFixtureInspector.Inspect(Path.Combine(root, "api-demo"));
        var (_, workerKind, _) = GauntletFixtureInspector.Inspect(Path.Combine(root, "worker-demo"));

        Assert.Equal(HttpSurfaceKind.Web, spaKind);
        Assert.Equal("SPA Web App", spaLabel);
        Assert.Equal(HttpSurfaceKind.Web, ssrKind);
        Assert.Equal("Server-Rendered Cookie App", ssrLabel);
        Assert.Equal(HttpSurfaceKind.Http, apiKind);
        Assert.False(apiReport.WebViewsRequired);
        Assert.Equal(HttpSurfaceKind.WorkerNone, workerKind);
        Assert.True((await files.Read(Path.Combine(root, "spa-demo"), ct)).IsSuccess);
        Assert.True((await files.Read(Path.Combine(root, "ssr-demo"), ct)).IsSuccess);
        Assert.True((await files.Read(Path.Combine(root, "api-demo"), ct)).IsSuccess);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task Loopback_transport_executes_and_replays_duplicate_webhook_against_real_listener()
    {
        var ct = TestContext.Current.CancellationToken;
        var port = FreeLoopbackPort();
        var serverTask = ServeTwoWebhooksAsync(port, ct);

        using var transport = new LoopbackHttpSurfaceTransport(new FakeTimeProvider());
        var runner = new HttpSurfaceRunner(transport);
        var url = string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}");
        var owned = HttpSurfaceTarget.Create(url, frontDoorPort: port, authToken: "owned-token-123").Value;
        var foreign = HttpSurfaceTarget.Create(url).Value;

        var refused = await runner.Execute(foreign, new HttpSurfaceRequest("POST", "/webhooks/order", "{}", DuplicateCopies: 1), ct);
        var result = await runner.Execute(owned, new HttpSurfaceRequest("POST", "/webhooks/order", """{"event_key":"ord-1"}""", DuplicateCopies: 1), ct);
        var seenToken = await serverTask;

        Assert.Equal(WorkshopErrors.WorkshopDuplicateRefused.Code, refused.Error.Code);
        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.Count);
        Assert.Equal("owned-token-123", seenToken);
        Assert.Equal("2", runner.InspectJsonPath(result.Value[1], "$.orders_count").Value.Value);
        Assert.Equal("true", runner.InspectJsonPath(result.Value[1], "$.duplicate").Value.Value);
    }

    private static async Task<string> ServeTwoWebhooksAsync(int port, CancellationToken ct)
    {
        using var listener = new HttpListener();
        listener.Prefixes.Add(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}/"));
        listener.Start();
        var seenToken = string.Empty;
        for (var i = 1; i <= 2; i++)
        {
            var ctx = await listener.GetContextAsync();
            seenToken = ctx.Request.Headers["X-Sindri-Workshop-Token"] ?? string.Empty;
            var json = string.Create(CultureInfo.InvariantCulture, $"{{\"ok\":true,\"orders_count\":{i},\"duplicate\":{(i > 1 ? "true" : "false")}}}");
            var bytes = Encoding.UTF8.GetBytes(json);
            ctx.Response.StatusCode = 200;
            ctx.Response.Headers["traceparent"] = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01";
            ctx.Response.ContentType = "application/json";
            await ctx.Response.OutputStream.WriteAsync(bytes, ct);
            ctx.Response.Close();
        }

        return seenToken;
    }

    private static string FindGauntletRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "fixtures", "workshop", "gauntlet");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("tests/fixtures/workshop/gauntlet not found from " + AppContext.BaseDirectory);
    }

    private static int FreeLoopbackPort()
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.LocalEndPoint!).Port;   // why: Bind(0) always assigns an IPEndPoint
    }

    private sealed class StubTransport(params HttpSurfaceReply[] replies) : IHttpSurfaceTransport
    {
        private int _index;

        public int Calls { get; private set; }

        public ValueTask<Result<HttpSurfaceReply>> Send(HttpSurfaceTarget target, HttpSurfaceRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            var reply = replies[Math.Min(_index++, replies.Length - 1)];
            return ValueTask.FromResult(Results.Success(reply));
        }
    }
}
