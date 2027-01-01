using System.Net;
using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Features.GetWorkshopBootstrap;
using Aw.Sindri.Features.GetWorkshopXray;
using Aw.Sindri.Features.ListWorkshopRuns;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Infrastructure.Workshop;
using Aw.Sindri.Infrastructure.Workshop.Otel;
using Aw.Sindri.Infrastructure.Workshop.Proxy;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Callers;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Verifies owner-only proxy bootstrap handoff, ProxyAuth enforcement, token isolation, and live X-Ray capture (issue 7464).</summary>
public sealed class WorkshopBootstrapTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task GetWorkshopBootstrap_is_owner_only_and_refuses_session_mate_and_paired_device()
    {
        var ct = TestContext.Current.CancellationToken;
        var runId = WorkshopRunId.From(new string('d', 32));
        var run = new WorkshopRun(runId, "demo", "/work/demo", WorkshopRunState.Ready, Detail: null, "http://127.0.0.1:5173/", KnownInstants.Epoch, EndedAt: null, [])
        {
            FrontDoorUrl = "http://localhost:4101",
        };
        var stub = new StubFrontDoorRunner(run, new WorkshopFrontDoor("http://localhost:4101", "http://localhost:4101/_sindri/bootstrap?token=abc123"));

        var owner = await new GetWorkshopBootstrapService(new FixedCallerContextAccessor(WorkshopRig.Human()), stub, stub)
            .Handle(new GetWorkshopBootstrapRequest(runId.Value), ct);
        Assert.True(owner.IsSuccess);
        Assert.Equal((runId, "http://localhost:4101", "http://localhost:4101/_sindri/bootstrap?token=abc123"), (owner.Value.RunId, owner.Value.FrontDoorUrl, owner.Value.BootstrapUrl));

        CallerContext[] nonOwners =
        [
            new CallerContextBuilder().Session().InRepo("demo").Build(),
            new CallerContextBuilder().Mate().InRepo("demo").Build(),
            CallerContext.Remote(DeviceId.From("dev_00000000000000000000000000000001"), new SequentialIdGenerator()),
            new CallerContextBuilder().Service("worker").Build(),
        ];
        foreach (var caller in nonOwners)
        {
            var refused = await new GetWorkshopBootstrapService(new FixedCallerContextAccessor(caller), stub, stub)
                .Handle(new GetWorkshopBootstrapRequest(runId.Value), ct);
            Assert.Equal(SindriErrors.AuthRefused.Code, refused.Error.Code);
        }

        var unknown = await new GetWorkshopBootstrapService(new FixedCallerContextAccessor(WorkshopRig.Human()), stub, stub)
            .Handle(new GetWorkshopBootstrapRequest("missing"), ct);
        Assert.Equal(SindriErrors.WorkshopRunUnknown.Code, unknown.Error.Code);

        var withoutProxy = new StubFrontDoorRunner(run with { FrontDoorUrl = null }, frontDoor: null);
        var noProxy = await new GetWorkshopBootstrapService(new FixedCallerContextAccessor(WorkshopRig.Human()), withoutProxy, withoutProxy)
            .Handle(new GetWorkshopBootstrapRequest(runId.Value), ct);
        Assert.True(noProxy.IsSuccess);
        Assert.Null(noProxy.Value.FrontDoorUrl);
        Assert.Null(noProxy.Value.BootstrapUrl);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Runner_bootstrap_handoff_authenticates_front_door_populates_xray_and_keeps_runs_token_free()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var rig = new RunnerRig();
        var runner = rig.Runner(proxy: new LoopbackWorkshopProxy(TimeProvider.System, Redactor.Default), otel: new LoopbackOtelReceiver());
        var started = rig.Start(runner, RunnerRig.Server());
        var ready = await RunnerRig.Until(runner, started.Id, WorkshopRunState.Ready);

        Assert.NotNull(ready.FrontDoorUrl);
        var runsJson = Encoding.UTF8.GetString(AwJson.Serialize(new ListWorkshopRunsResponse(runner.List()), SliceHarness.Json));
        Assert.DoesNotContain("token=", runsJson, StringComparison.OrdinalIgnoreCase);

        var bootstrap = await new GetWorkshopBootstrapService(new FixedCallerContextAccessor(WorkshopRig.Human()), runner, runner)
            .Handle(new GetWorkshopBootstrapRequest(ready.Id.Value), ct);
        Assert.True(bootstrap.IsSuccess);
        Assert.Equal(ready.FrontDoorUrl, bootstrap.Value.FrontDoorUrl);
        Assert.NotNull(bootstrap.Value.BootstrapUrl);
        Assert.Contains("/_sindri/bootstrap?token=", bootstrap.Value.BootstrapUrl, StringComparison.Ordinal);

        var token = bootstrap.Value.BootstrapUrl[(bootstrap.Value.BootstrapUrl.IndexOf("token=", StringComparison.Ordinal) + 6)..];
        Assert.DoesNotContain(token, runsJson, StringComparison.Ordinal);

        using var unauthed = new HttpClient(new SocketsHttpHandler { UseProxy = false, UseCookies = false });
        using var forbidden = await unauthed.GetAsync(new Uri($"{ready.FrontDoorUrl}/"), ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        var cookies = new CookieContainer();
        using var browser = new HttpClient(new SocketsHttpHandler { UseProxy = false, UseCookies = true, CookieContainer = cookies, AllowAutoRedirect = true });
        using var home = await browser.GetAsync(new Uri(bootstrap.Value.BootstrapUrl), ct);
        Assert.Equal(HttpStatusCode.OK, home.StatusCode);
        Assert.Equal(new Uri($"{ready.FrontDoorUrl}/"), home.RequestMessage?.RequestUri);

        using var next = await browser.GetAsync(new Uri($"{ready.FrontDoorUrl}/?probe=1"), ct);
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);

        var xray = await WaitForXrayEntriesAsync(runner, ready.Id, ct);
        Assert.Contains(xray.Entries, static e => string.Equals(e.Path, "/?probe=1", StringComparison.Ordinal) && e.Status == 200);
        Assert.DoesNotContain(token, Encoding.UTF8.GetString(AwJson.Serialize(xray, SliceHarness.Json)), StringComparison.Ordinal);

        _ = await runner.Stop(started.Id, ct);
        Assert.Null(runner.ReadFrontDoor(started.Id));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Bootstrap_http_endpoint_enforces_owner_only_sets_no_store_and_keeps_runs_token_free()
    {
        var ct = TestContext.Current.CancellationToken;
        var runId = WorkshopRunId.From(new string('e', 32));
        var proxyToken = new string('f', 32);
        var run = new WorkshopRun(runId, "demo", "/work/demo", WorkshopRunState.Ready, Detail: null, "http://127.0.0.1:5173/", KnownInstants.Epoch, EndedAt: null, [])
        {
            FrontDoorUrl = "http://localhost:4101",
        };
        var stub = new StubFrontDoorRunner(run, new WorkshopFrontDoor("http://localhost:4101", $"http://localhost:4101/_sindri/bootstrap?token={proxyToken}"));

        using var home = new TempHome();
        var token = new HumanToken("token-for-bootstrap-http-test");
        await using var app = await CallerHost.Start(
            n => n == "AW_SINDRI_HOME" ? home.Path : null,
            token,
            more: services =>
            {
                _ = services.Replace(ServiceDescriptor.Singleton<IWorkshopRunner>(stub));
                _ = services.Replace(ServiceDescriptor.Singleton<IWorkshopFrontDoor>(stub));
            });
        using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()), Timeout = TimeSpan.FromSeconds(10) };

        await AssertOwnerBootstrapHttpAsync(http, runId, token, proxyToken, ct);
        await AssertNonOwnerAndRunsHttpAsync(http, runId, token, proxyToken);
        await app.StopAsync(ct);
    }

    private static async Task AssertOwnerBootstrapHttpAsync(HttpClient http, WorkshopRunId runId, HumanToken token, string secret, CancellationToken ct)
    {
        using var ownerReq = Get($"/sindri/workshop/runs/{runId.Value}/bootstrap", Human(token.Value));
        using var ownerResp = await http.SendAsync(ownerReq, ct);
        Assert.Equal(HttpStatusCode.OK, ownerResp.StatusCode);
        Assert.True(ownerResp.Headers.CacheControl?.NoStore);
        var body = await ownerResp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(body);
        Assert.Equal("http://localhost:4101", doc.RootElement.GetProperty("frontDoorUrl").GetString());
        Assert.Equal($"http://localhost:4101/_sindri/bootstrap?token={secret}", doc.RootElement.GetProperty("bootstrapUrl").GetString());
    }

    private static async Task AssertNonOwnerAndRunsHttpAsync(HttpClient http, WorkshopRunId runId, HumanToken token, string secret)
    {
        using (AsSession())
        {
            var sessionResp = await http.Ask(Get($"/sindri/workshop/runs/{runId.Value}/bootstrap", Human(token.Value)));
            Assert.Equal((HttpStatusCode.Forbidden, SindriErrors.AuthRefused.Code), (sessionResp.Status, sessionResp.Code));
            Assert.DoesNotContain(secret, sessionResp.Body, StringComparison.Ordinal);
        }

        var unauthedResp = await http.Ask(Get($"/sindri/workshop/runs/{runId.Value}/bootstrap", Human(token: null)));
        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-001"), (unauthedResp.Status, unauthedResp.Code));
        Assert.DoesNotContain(secret, unauthedResp.Body, StringComparison.Ordinal);

        var unknownResp = await http.Ask(Get("/sindri/workshop/runs/missing/bootstrap", Human(token.Value)));
        Assert.Equal((HttpStatusCode.NotFound, SindriErrors.WorkshopRunUnknown.Code), (unknownResp.Status, unknownResp.Code));

        var runsResp = await http.Ask(Get("/sindri/workshop/runs", Human(token.Value)));
        Assert.Equal(HttpStatusCode.OK, runsResp.Status);
        Assert.DoesNotContain(secret, runsResp.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("bootstrap", runsResp.Body, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<GetWorkshopXrayResponse> WaitForXrayEntriesAsync(WorkshopRunner runner, WorkshopRunId runId, CancellationToken ct)
    {
        var service = new GetWorkshopXrayService(new FixedCallerContextAccessor(WorkshopRig.Human()), runner, runner, new RedactingScrubber(Redactor.Default));
        GetWorkshopXrayResponse? latest = null;
        for (var i = 0; i < 100; i++)
        {
            var answer = await service.Handle(new GetWorkshopXrayRequest(runId.Value), ct);
            latest = answer.Value;
            if (latest.Entries.Any(static e => string.Equals(e.Path, "/?probe=1", StringComparison.Ordinal)))
            {
                return latest;
            }

            await Task.Delay(20, ct);
        }

        return latest ?? throw new InvalidOperationException("X-Ray response was never read");
    }

    private sealed class StubFrontDoorRunner(WorkshopRun run, WorkshopFrontDoor? frontDoor) : IWorkshopRunner, IWorkshopFrontDoor
    {
        public Result<WorkshopRun> Start(ApprovedWorkshop approved) => run;

        public IReadOnlyList<WorkshopRun> List() => [run];

        public ValueTask<Result<WorkshopRun>> Stop(WorkshopRunId id, CancellationToken cancellationToken) => ValueTask.FromResult<Result<WorkshopRun>>(run);

        public ValueTask StopAll(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<int> Recover(CancellationToken cancellationToken) => ValueTask.FromResult(0);

        public WorkshopFrontDoor? ReadFrontDoor(WorkshopRunId id) => id == run.Id ? frontDoor : null;
    }
}
