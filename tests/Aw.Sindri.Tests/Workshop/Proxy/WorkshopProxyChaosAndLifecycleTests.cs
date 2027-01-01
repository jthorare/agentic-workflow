using System.Globalization;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Workshop.Proxy;
using Aw.Sindri.Host;
using Aw.Sindri.Infrastructure.Registration;
using Aw.Sindri.Infrastructure.Workshop.Proxy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Workshop.Proxy;

public sealed class WorkshopProxyChaosAndLifecycleTests
{
    [Fact, Trait("Lane", "integration")]
    public async Task Request_gate_supports_drop_delay_hold_until_and_duplicate()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero));
        var gate = new TestRequestGate((req, _) => req.Path switch
        {
            "/drop" => ValueTask.FromResult(WorkshopGateDecision.Drop()),
            "/delay" => ValueTask.FromResult(WorkshopGateDecision.WithDelay(TimeSpan.FromSeconds(5))),
            "/hold" => ValueTask.FromResult(WorkshopGateDecision.HoldUntil(clock.GetUtcNow().AddSeconds(10))),
            "/dup" => ValueTask.FromResult(WorkshopGateDecision.Duplicate(count: 2)),
            _ => ValueTask.FromResult(WorkshopGateDecision.Allow()),
        });

        var proxy = new LoopbackWorkshopProxy(clock);
        await using var handle = await proxy.Start(new WorkshopProxyOptions(upstream.Port, RequestGate: gate), ct);
        using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false, UseCookies = false });

        using var dropped = await client.SendAsync(AuthedGet($"{handle.FrontDoorUrl}/drop", handle.Token), ct);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, dropped.StatusCode);
        Assert.Empty(upstream.Requests);

        var delayedTask = client.SendAsync(AuthedGet($"{handle.FrontDoorUrl}/delay", handle.Token), ct);
        await WaitUntilGatePauses(delayedTask, clock, TimeSpan.FromSeconds(5), ct);
        using var delayed = await delayedTask;
        Assert.Equal(HttpStatusCode.OK, delayed.StatusCode);

        var heldTask = client.SendAsync(AuthedGet($"{handle.FrontDoorUrl}/hold", handle.Token), ct);
        await WaitUntilGatePauses(heldTask, clock, TimeSpan.FromSeconds(10), ct);
        using var held = await heldTask;
        Assert.Equal(HttpStatusCode.OK, held.StatusCode);

        var beforeDup = upstream.Requests.Count;
        using var dup = await client.SendAsync(AuthedGet($"{handle.FrontDoorUrl}/dup", handle.Token), ct);
        Assert.Equal(HttpStatusCode.OK, dup.StatusCode);
        Assert.Equal(beforeDup + 2, upstream.Requests.Count);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task DisposeAsync_closes_listeners_and_active_sse_and_websocket_sockets_cleanly()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        var proxy = new LoopbackWorkshopProxy(TimeProvider.System);
        var handle = await proxy.Start(new WorkshopProxyOptions(upstream.Port), ct);
        var proxyPort = handle.ProxyPort;
        var postHogPort = handle.PostHogPort;

        using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false, UseCookies = false });
        using var sseResp = await client.SendAsync(AuthedGet($"{handle.FrontDoorUrl}/events", handle.Token), HttpCompletionOption.ResponseHeadersRead, ct);
        await using var sseStream = await sseResp.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(sseStream, Encoding.UTF8);
        Assert.Equal("data: tick-1", await reader.ReadLineAsync(ct));

        using var ws = new ClientWebSocket();
        ws.Options.SetRequestHeader("Cookie", $"__sindri_workshop={handle.Token}");
        ws.Options.SetRequestHeader("Origin", handle.FrontDoorUrl);
        await ws.ConnectAsync(new Uri(string.Create(CultureInfo.InvariantCulture, $"ws://localhost:{proxyPort}/ws")), ct);

        Assert.True(await WorkshopListenerProbe.FrontDoorHears(handle, ct));
        Assert.True(await WorkshopListenerProbe.PostHogHears(handle, ct));

        await handle.DisposeAsync();
        await handle.DisposeAsync();

        // Another test can take the freed ports at once (issue 7574), so the listeners are asked and not the port numbers.
        using var front = new WorkshopListenerProbe.Stranger(proxyPort);
        using var events = new WorkshopListenerProbe.Stranger(postHogPort);
        Assert.False(await WorkshopListenerProbe.FrontDoorHears(handle, ct));
        Assert.False(await WorkshopListenerProbe.PostHogHears(handle, ct));
    }

    [Fact, Trait("Lane", "unit")]
    public void WorkshopInfrastructure_registers_IWorkshopProxy_and_JsonContext_round_trips_traffic_entry()
    {
        var options = SindriJson.CreateOptions();
        var services = new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddSingleton(options)
            .AddSingleton<ISindriHome>(new StaticHome("/tmp/sindri-proxy-di-test"))
            .AddSingleton<ITextScrubber>(new PassThroughScrubber())
            .AddWorkshopInfrastructure(static _ => null);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        var proxy = provider.GetRequiredService<IWorkshopProxy>();
        _ = Assert.IsType<LoopbackWorkshopProxy>(proxy);

        var entry = new WorkshopTrafficEntry(1, "GET", "/api/orders", 200, 12, "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01", new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero), Uncovered: false);
        var json = AwJson.Serialize(entry, options);
        var roundTripped = AwJson.Deserialize<WorkshopTrafficEntry>(json, options);
        Assert.True(roundTripped.IsSuccess);
        Assert.Equal(entry, roundTripped.Value);
    }

    private static async Task WaitUntilGatePauses(Task<HttpResponseMessage> pending, FakeTimeProvider clock, TimeSpan advance, CancellationToken ct)
    {
        for (var i = 0; i < 40 && !pending.IsCompleted; i++)
        {
            await Task.Delay(15, ct);
            if (i >= 2)
            {
                clock.Advance(advance);
                break;
            }
        }
    }

    private static HttpRequestMessage AuthedGet(string url, string token)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, new Uri(url));
        req.Headers.Add("Cookie", $"__sindri_workshop={token}");
        return req;
    }

    private sealed class StaticHome(string path) : ISindriHome
    {
        public string Path { get; } = path;
    }

    private sealed class PassThroughScrubber : ITextScrubber
    {
        public string Scrub(string text) => text;
    }
}
