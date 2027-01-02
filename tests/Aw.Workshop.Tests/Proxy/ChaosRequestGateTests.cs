using System.Diagnostics;
using System.Globalization;
using System.Net;
using Aw.Workshop.Core.Chaos;
using Aw.Workshop.Core.Multiverse;
using Aw.Workshop.Core.Proxy;
using Aw.Workshop.Infrastructure.Chaos;
using Aw.Workshop.Infrastructure.Multiverse;
using Aw.Workshop.Infrastructure.Proxy;

namespace Aw.Workshop.Tests.Proxy;

/// <summary>Chaos rules and Multiverse replay over real sockets: real apps behind real proxies that share one engine.</summary>
public sealed class ChaosRequestGateTests
{
    private static readonly MultiverseWorldId _main = MultiverseWorldId.From("w-main");
    private static readonly MultiverseWorldId _fix = MultiverseWorldId.From("w-fix");
    private static readonly TrustPolicy _policy = new(["127.0.0.1"], []);

    [Fact, Trait("Lane", "integration")]
    public async Task Rules_drop_duplicate_and_delay_requests_that_cross_the_proxy()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new UpstreamTestServer();
        var engine = new ChaosScheduleEngine(TimeProvider.System, _policy);
        await using var proxy = await StartProxy(app, engine, ct);
        using var client = Client();

        var rule = Add(engine, new ChaosRule(ChaosRuleId.From("drop"), "/api/orders", "POST", ChaosAction.Drop));
        using (var dropped = await client.SendAsync(HttpWorldDriver.Order(proxy), ct))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, dropped.StatusCode);
            Assert.Equal("dropped", Assert.Single(dropped.Headers.GetValues("X-Sindri-Chaos")));
        }

        Assert.Empty(app.Requests);
        Assert.True(engine.RemoveRule(rule));

        rule = Add(engine, new ChaosRule(ChaosRuleId.From("dup"), "/api/orders", "POST", ChaosAction.Duplicate, DuplicateCount: 3));
        using (var duplicated = await client.SendAsync(HttpWorldDriver.Order(proxy), ct))
        {
            Assert.Equal("echo:order", await duplicated.Content.ReadAsStringAsync(ct));
        }

        Assert.Equal(3, app.Requests.Count);
        Assert.All(app.Requests, static r => Assert.Equal("order", r.Body));
        Assert.True(engine.RemoveRule(rule));

        _ = Add(engine, new ChaosRule(ChaosRuleId.From("slow"), "/api/orders", "POST", ChaosAction.Delay, DelayMs: 120));
        var started = Stopwatch.GetTimestamp();
        using var delayed = await client.SendAsync(HttpWorldDriver.Order(proxy), ct);
        Assert.Equal(HttpStatusCode.OK, delayed.StatusCode);
        Assert.True(Stopwatch.GetElapsedTime(started) >= TimeSpan.FromMilliseconds(115));
        Assert.Equal([503, 200, 200], proxy.TrafficSnapshot().Select(static t => t.Status));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_rule_is_refused_when_the_app_is_not_an_owned_origin()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new UpstreamTestServer();
        var engine = new ChaosScheduleEngine(TimeProvider.System, TrustPolicy.Empty);
        await using var proxy = await StartProxy(app, engine, ct);
        using var client = Client();
        _ = Add(engine, new ChaosRule(ChaosRuleId.From("dup"), "/api/orders", "POST", ChaosAction.Duplicate));

        using var refused = await client.SendAsync(HttpWorldDriver.Order(proxy), ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
        Assert.Empty(app.Requests);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task One_barrier_holds_the_click_in_both_worlds_and_replay_reports_the_world_that_diverged()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var mainApp = new UpstreamTestServer();
        await using var fixApp = new UpstreamTestServer();
        var engine = new ChaosScheduleEngine(TimeProvider.System, _policy);
        await using var mainProxy = await StartProxy(mainApp, engine, ct);
        await using var fixProxy = await StartProxy(fixApp, engine, ct);
        using var client = Client();
        var worlds = Worlds(client, engine, mainProxy, fixProxy);

        var barrier = ChaosBarrierId.From("both");
        var hold = new ChaosRule(ChaosRuleId.From("hold"), "/api/orders", "POST", ChaosAction.HoldUntil, BarrierId: barrier);
        Assert.True(worlds.AddSharedRule(hold, UrlTrustTier.Owned).IsSuccess);
        var clicks = Task.WhenAll(client.SendAsync(HttpWorldDriver.Order(mainProxy), ct), client.SendAsync(HttpWorldDriver.Order(fixProxy), ct));
        while (engine.HeldCount < 2)
        {
            await Task.Delay(5, ct);
        }

        Assert.Empty(mainApp.Requests);
        Assert.Empty(fixApp.Requests);
        Assert.Equal(2, worlds.ReleaseBarrier(barrier));
        Assert.All(await clicks, static r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.True(engine.RemoveRule(hold.Id));

        await fixApp.DisposeAsync();
        var action = new MultiverseAction("click", new SemanticTarget(TestId: SemanticTestId.From("place-order")));
        var replay = (await worlds.ReplayAsync(action, ct)).Value;

        Assert.True(replay.Dispatched);
        var difference = Assert.Single(replay.Divergences);
        Assert.True(difference.Diverged);
        Assert.Equal(_fix, difference.WorldId);
        Assert.Equal([200, 200], mainProxy.TrafficSnapshot().Select(static t => t.Status));
        Assert.Equal([200, 502], fixProxy.TrafficSnapshot().Select(static t => t.Status));
    }

    private static MultiverseReplayCoordinator Worlds(HttpClient client, ChaosScheduleEngine engine, WorkshopProxyHandle mainProxy, WorkshopProxyHandle fixProxy)
    {
        var session = MultiverseSession.Create(
        [
            new(_main, "main", "Main", new Uri(mainProxy.FrontDoorUrl)),
            new(_fix, "fix/orders", "Fix", new Uri(fixProxy.FrontDoorUrl)),
        ]).Value;
        var proxies = new Dictionary<MultiverseWorldId, WorkshopProxyHandle> { [_main] = mainProxy, [_fix] = fixProxy };
        return new MultiverseReplayCoordinator(session, new HttpWorldDriver(client, proxies), engine);
    }

    private static ChaosRuleId Add(ChaosScheduleEngine engine, ChaosRule rule)
    {
        Assert.True(engine.AddRule(rule, UrlTrustTier.Owned).IsSuccess);
        return rule.Id;
    }

    private static async Task<WorkshopProxyHandle> StartProxy(UpstreamTestServer app, ChaosScheduleEngine engine, CancellationToken ct)
    {
        var address = new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{app.Port}"));
        return await new LoopbackWorkshopProxy(TimeProvider.System).Start(new WorkshopProxyOptions(app.Port, RequestGate: new ChaosRequestGate(engine, address)), ct);
    }

    private static HttpClient Client() => new(new SocketsHttpHandler { UseProxy = false, UseCookies = false });
}
