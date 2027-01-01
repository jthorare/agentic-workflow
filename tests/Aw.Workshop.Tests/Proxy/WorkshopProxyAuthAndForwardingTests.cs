using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using Aw.Workshop.Core.Proxy;
using Aw.Workshop.Infrastructure.Proxy;

namespace Aw.Workshop.Tests.Proxy;

public sealed class WorkshopProxyAuthAndForwardingTests
{
    [Fact, Trait("Lane", "integration")]
    public async Task Bootstrap_sets_strict_httponly_cookie_and_forwards_http_without_leaking_proxy_cookie()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        var proxy = new LoopbackWorkshopProxy(TimeProvider.System);
        await using var handle = await proxy.Start(new WorkshopProxyOptions(upstream.Port), ct);

        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"http://localhost:{handle.ProxyPort}"), handle.FrontDoorUrl);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"http://localhost:{handle.ProxyPort}/_sindri/bootstrap?token={handle.Token}"), handle.BootstrapUrl);
        Assert.Equal(64, handle.Token.Length);
        Assert.All(handle.Token, c => Assert.True(char.IsAsciiHexDigitLower(c)));

        using var client = CreateNoRedirectClient();
        using var boot = await client.GetAsync(new Uri(handle.BootstrapUrl), ct);
        Assert.Equal(HttpStatusCode.Found, boot.StatusCode);
        Assert.Equal("/", boot.Headers.Location?.OriginalString);
        var setCookie = Assert.Single(boot.Headers.GetValues("Set-Cookie"));
        Assert.Contains($"__sindri_workshop={handle.Token}", setCookie, StringComparison.Ordinal);
        Assert.Contains("HttpOnly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SameSite=Strict", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Path=/", setCookie, StringComparison.OrdinalIgnoreCase);

        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri($"{handle.FrontDoorUrl}/api/orders"))
        {
            Content = new StringContent("item=42", Encoding.UTF8, "text/plain"),
        };
        req.Headers.Add("Cookie", $"__sindri_workshop={handle.Token}; app_session=abc");
        using var resp = await client.SendAsync(req, ct);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("echo:item=42", await resp.Content.ReadAsStringAsync(ct));

        var seen = Assert.Single(upstream.Requests);
        Assert.Equal("app_session=abc", seen.Headers["Cookie"]);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Rejects_missing_or_invalid_token_with_403()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        var proxy = new LoopbackWorkshopProxy(TimeProvider.System);
        await using var handle = await proxy.Start(new WorkshopProxyOptions(upstream.Port), ct);
        using var client = CreateNoRedirectClient();

        using var noAuth = await client.GetAsync(new Uri($"{handle.FrontDoorUrl}/api/hello"), ct);
        Assert.Equal(HttpStatusCode.Forbidden, noAuth.StatusCode);

        using var badBoot = await client.GetAsync(new Uri($"{handle.FrontDoorUrl}/_sindri/bootstrap?token=0000"), ct);
        Assert.Equal(HttpStatusCode.Forbidden, badBoot.StatusCode);

        using var badCookieReq = new HttpRequestMessage(HttpMethod.Get, new Uri($"{handle.FrontDoorUrl}/api/hello"));
        badCookieReq.Headers.Add("Cookie", "__sindri_workshop=wrong");
        using var badCookie = await client.SendAsync(badCookieReq, ct);
        Assert.Equal(HttpStatusCode.Forbidden, badCookie.StatusCode);
        Assert.Empty(upstream.Requests);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Rejects_bad_host_and_foreign_origin_with_403_and_accepts_loopback_ip()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        var proxy = new LoopbackWorkshopProxy(TimeProvider.System);
        await using var handle = await proxy.Start(new WorkshopProxyOptions(upstream.Port), ct);
        using var client = CreateNoRedirectClient();

        using var foreignOriginReq = AuthedGet($"{handle.FrontDoorUrl}/api/hello", handle.Token);
        foreignOriginReq.Headers.Add("Origin", "https://attacker.example");
        using var foreignOrigin = await client.SendAsync(foreignOriginReq, ct);
        Assert.Equal(HttpStatusCode.Forbidden, foreignOrigin.StatusCode);

        Assert.Equal(403, await SendRawHostRequest(handle.ProxyPort, string.Create(CultureInfo.InvariantCulture, $"evil.example:{handle.ProxyPort}"), handle.Token, ct));
        Assert.Equal(403, await SendRawHostRequest(handle.ProxyPort, "localhost:9999", handle.Token, ct));
        Assert.Empty(upstream.Requests);

        var loopbackHost = string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{handle.ProxyPort}");
        Assert.Equal(200, await SendRawHostRequest(handle.ProxyPort, loopbackHost, handle.Token, ct));
        _ = Assert.Single(upstream.Requests);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Forwards_sse_stream_incrementally_before_stream_closes()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        var proxy = new LoopbackWorkshopProxy(TimeProvider.System);
        await using var handle = await proxy.Start(new WorkshopProxyOptions(upstream.Port), ct);
        using var client = CreateNoRedirectClient();

        using var req = new HttpRequestMessage(HttpMethod.Get, new Uri($"{handle.FrontDoorUrl}/events"));
        req.Headers.Add("Cookie", $"__sindri_workshop={handle.Token}");
        using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("text/event-stream", resp.Content.Headers.ContentType?.MediaType);

        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var first = await reader.ReadLineAsync(ct);
        Assert.Equal("data: tick-1", first);

        upstream.ReleaseSseSecondEvent();
        _ = await reader.ReadLineAsync(ct);
        var second = await reader.ReadLineAsync(ct);
        Assert.Equal("data: tick-2", second);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Forwards_websocket_messages_and_blocks_foreign_origin_upgrade()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        var proxy = new LoopbackWorkshopProxy(TimeProvider.System);
        await using var handle = await proxy.Start(new WorkshopProxyOptions(upstream.Port), ct);

        var wsUri = new Uri(string.Create(CultureInfo.InvariantCulture, $"ws://localhost:{handle.ProxyPort}/ws"));
        using var foreignWs = new ClientWebSocket();
        foreignWs.Options.SetRequestHeader("Cookie", $"__sindri_workshop={handle.Token}");
        foreignWs.Options.SetRequestHeader("Origin", "https://evil.example");
        _ = await Assert.ThrowsAsync<WebSocketException>(() => foreignWs.ConnectAsync(wsUri, ct));

        using var ws = new ClientWebSocket();
        ws.Options.SetRequestHeader("Cookie", $"__sindri_workshop={handle.Token}");
        ws.Options.SetRequestHeader("Origin", handle.FrontDoorUrl);
        await ws.ConnectAsync(wsUri, ct);

        var payload = Encoding.UTF8.GetBytes("ping-workshop");
        await ws.SendAsync(payload, WebSocketMessageType.Text, endOfMessage: true, ct);
        var recv = new byte[64];
        var result = await ws.ReceiveAsync(recv, ct);
        Assert.Equal("echo:ping-workshop", Encoding.UTF8.GetString(recv, 0, result.Count));
        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", ct);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Propagates_traceparent_scrubs_secrets_excludes_bundler_assets_and_bounds_ring_buffer()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        var proxy = new LoopbackWorkshopProxy(TimeProvider.System);
        await using var handle = await proxy.Start(new WorkshopProxyOptions(upstream.Port, TrafficCapacity: 5), ct);
        using var client = CreateNoRedirectClient();

        var fixedTrace = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01";
        var secret = "ghp_" + new string('a', 36);
        using var req1 = AuthedGet($"{handle.FrontDoorUrl}/api/auth?token={secret}", handle.Token);
        req1.Headers.Add("traceparent", fixedTrace);
        using var resp1 = await client.SendAsync(req1, ct);
        Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);

        using var vite = await client.SendAsync(AuthedGet($"{handle.FrontDoorUrl}/@vite/client", handle.Token), ct);
        using var tsx = await client.SendAsync(AuthedGet($"{handle.FrontDoorUrl}/src/App.tsx?t=99", handle.Token), ct);
        using var map = await client.SendAsync(AuthedGet($"{handle.FrontDoorUrl}/assets/app.js.map", handle.Token), ct);
        Assert.Equal(HttpStatusCode.OK, vite.StatusCode);
        Assert.Equal(HttpStatusCode.OK, tsx.StatusCode);
        Assert.Equal(HttpStatusCode.OK, map.StatusCode);

        var firstEntry = Assert.Single(await Recorded(handle, 1, ct));
        Assert.Equal(fixedTrace, firstEntry.Traceparent);
        Assert.DoesNotContain(secret, firstEntry.Path, StringComparison.Ordinal);
        Assert.False(firstEntry.Uncovered);

        for (var i = 0; i < 6; i++)
        {
            var itemUrl = string.Create(CultureInfo.InvariantCulture, $"{handle.FrontDoorUrl}/api/item/{i}");
            using var next = await client.SendAsync(AuthedGet(itemUrl, handle.Token), ct);
            Assert.Equal(HttpStatusCode.OK, next.StatusCode);
        }

        var entries = await Recorded(handle, 7, ct);
        Assert.Equal(5, entries.Count);
        Assert.Equal([3L, 4L, 5L, 6L, 7L], [.. entries.Select(static e => e.Id)]);
        Assert.All(entries, static e => Assert.StartsWith("00-", e.Traceparent, StringComparison.Ordinal));
    }

    // The client can finish reading the response before the proxy records its duration.
    private static async Task<IReadOnlyList<WorkshopTrafficEntry>> Recorded(WorkshopProxyHandle handle, long lastId, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(5));
        var entries = handle.TrafficSnapshot();
        while (entries.Count == 0 || entries[^1].Id < lastId)
        {
            await Task.Delay(10, limit.Token);
            entries = handle.TrafficSnapshot();
        }

        return entries;
    }

    private static HttpRequestMessage AuthedGet(string url, string token)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, new Uri(url));
        req.Headers.Add("Cookie", $"__sindri_workshop={token}");
        return req;
    }

    private static HttpClient CreateNoRedirectClient() =>
        new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false });

    private static async Task<int> SendRawHostRequest(int port, string hostHeader, string token, CancellationToken ct)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, port, ct);
        var stream = tcp.GetStream();
        var raw = $"GET /api/hello HTTP/1.1\r\nHost: {hostHeader}\r\nCookie: __sindri_workshop={token}\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(raw), ct);
        await stream.FlushAsync(ct);
        using var reader = new StreamReader(stream, Encoding.ASCII);
        var statusLine = await reader.ReadLineAsync(ct) ?? string.Empty;
        var parts = statusLine.Split(' ');
        return parts.Length >= 2 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var code) ? code : 0;
    }
}
