using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Aw.Sindri.Core.Workshop.Proxy;
using Aw.Sindri.Infrastructure.Workshop.Proxy;

namespace Aw.Sindri.Tests.Workshop.Proxy;

public sealed class WorkshopProxySecurityRegressionTests
{
    [Theory, Trait("Lane", "integration")]
    [InlineData("Transfer-Encoding: chunked\r\nContent-Length: 5\r\n")]
    [InlineData("Content-Length: 5\r\nContent-Length: 5\r\n")]
    [InlineData("Content-Length: 5\r\nContent-Length: 10\r\n")]
    [InlineData("Content-Length: +5\r\n")]
    [InlineData("Content-Length: 5a\r\n")]
    [InlineData("Transfer-Encoding: notchunked\r\n")]
    [InlineData("Transfer-Encoding: gzip, chunked\r\n")]
    [InlineData("Transfer-Encoding: chunked, chunked\r\n")]
    public async Task Rejects_smuggled_or_malformed_framing_headers_with_400(string badHeaders)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        var proxy = new LoopbackWorkshopProxy(TimeProvider.System);
        await using var handle = await proxy.Start(new WorkshopProxyOptions(upstream.Port), ct);

        var raw = string.Create(CultureInfo.InvariantCulture, $"POST /api/smuggle HTTP/1.1\r\nHost: localhost:{handle.ProxyPort}\r\nCookie: __sindri_workshop={handle.Token}\r\n{badHeaders}Connection: close\r\n\r\n0\r\n\r\n");
        var (status, _) = await SendRawAsync(handle.ProxyPort, raw, ct);
        Assert.Equal(400, status);
        Assert.Empty(upstream.Requests);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("GET  /api/a HTTP/1.1\r\nHost: localhost:{PORT}\r\nCookie: __sindri_workshop={TOKEN}\r\n\r\n")]
    [InlineData("GET /api/a HTTP/1.2\r\nHost: localhost:{PORT}\r\nCookie: __sindri_workshop={TOKEN}\r\n\r\n")]
    [InlineData("GET /api/a HTTP/1.1\r\nHost: localhost:{PORT}\r\nNoColonHeader\r\nCookie: __sindri_workshop={TOKEN}\r\n\r\n")]
    [InlineData("GET /api/a HTTP/1.1\r\nHost: localhost:{PORT}\r\nX-Space : bad\r\nCookie: __sindri_workshop={TOKEN}\r\n\r\n")]
    [InlineData("GET /api/a HTTP/1.1\r\nHost: localhost:{PORT}\r\nX(Bad): 1\r\nCookie: __sindri_workshop={TOKEN}\r\n\r\n")]
    [InlineData("GET /api/a HTTP/1.1\r\nHost: localhost:{PORT}\r\nX-Inject: ok\nX-Smuggled: 1\r\nCookie: __sindri_workshop={TOKEN}\r\n\r\n")]
    public async Task Rejects_malformed_request_line_or_header_injection_with_400(string template)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        var proxy = new LoopbackWorkshopProxy(TimeProvider.System);
        await using var handle = await proxy.Start(new WorkshopProxyOptions(upstream.Port), ct);

        var raw = template
            .Replace("{PORT}", handle.ProxyPort.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{TOKEN}", handle.Token, StringComparison.Ordinal);
        var (status, _) = await SendRawAsync(handle.ProxyPort, raw, ct);
        Assert.Equal(400, status);
        Assert.Empty(upstream.Requests);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Bootstrap_closes_connection_so_body_cannot_smuggle_second_request()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        var proxy = new LoopbackWorkshopProxy(TimeProvider.System);
        await using var handle = await proxy.Start(new WorkshopProxyOptions(upstream.Port), ct);

        var smuggled = string.Create(CultureInfo.InvariantCulture, $"GET /api/smuggled HTTP/1.1\r\nHost: localhost:{handle.ProxyPort}\r\nCookie: __sindri_workshop={handle.Token}\r\nConnection: close\r\n\r\n");
        var raw = string.Create(CultureInfo.InvariantCulture, $"GET /_sindri/bootstrap?token={handle.Token} HTTP/1.1\r\nHost: localhost:{handle.ProxyPort}\r\nContent-Length: {smuggled.Length}\r\nConnection: keep-alive\r\n\r\n{smuggled}");
        var (status, response) = await SendRawAsync(handle.ProxyPort, raw, ct);

        Assert.Equal(302, status);
        Assert.Contains("Connection: close", response, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(upstream.Requests);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Rejects_bad_chunked_terminator_eof_or_oversized_trailers_and_allows_valid_chunked()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        var proxy = new LoopbackWorkshopProxy(TimeProvider.System);
        await using var handle = await proxy.Start(new WorkshopProxyOptions(upstream.Port), ct);

        var badTerminator = string.Create(CultureInfo.InvariantCulture, $"POST /api/c HTTP/1.1\r\nHost: localhost:{handle.ProxyPort}\r\nCookie: __sindri_workshop={handle.Token}\r\nTransfer-Encoding: chunked\r\n\r\n2\r\nabXX0\r\n\r\n");
        Assert.Equal(400, (await SendRawAsync(handle.ProxyPort, badTerminator, ct)).Status);

        var eofTrailer = string.Create(CultureInfo.InvariantCulture, $"POST /api/c HTTP/1.1\r\nHost: localhost:{handle.ProxyPort}\r\nCookie: __sindri_workshop={handle.Token}\r\nTransfer-Encoding: chunked\r\n\r\n0\r\nX-Half: 1\r\n");
        Assert.Equal(400, (await SendRawAsync(handle.ProxyPort, eofTrailer, halfCloseSend: true, ct)).Status);

        var bigTrailers = string.Concat(Enumerable.Repeat("X-Trailer: " + new string('z', 500) + "\r\n", 140));
        var oversized = string.Create(CultureInfo.InvariantCulture, $"POST /api/c HTTP/1.1\r\nHost: localhost:{handle.ProxyPort}\r\nCookie: __sindri_workshop={handle.Token}\r\nTransfer-Encoding: chunked\r\n\r\n0\r\n{bigTrailers}\r\n");
        Assert.Equal(400, (await SendRawAsync(handle.ProxyPort, oversized, ct)).Status);
        Assert.Empty(upstream.Requests);

        var valid = string.Create(CultureInfo.InvariantCulture, $"POST /api/c HTTP/1.1\r\nHost: localhost:{handle.ProxyPort}\r\nCookie: __sindri_workshop={handle.Token}\r\nTransfer-Encoding: chunked\r\nConnection: close\r\n\r\n5\r\nhello\r\n0\r\nX-Check: 1\r\n\r\n");
        var (okStatus, okResp) = await SendRawAsync(handle.ProxyPort, valid, ct);
        Assert.Equal(200, okStatus);
        Assert.Contains("echo:hello", okResp, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task PostHog_cors_rejects_prefix_bypass_and_accepts_strict_loopback_origin()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        var proxy = new LoopbackWorkshopProxy(TimeProvider.System);
        await using var handle = await proxy.Start(new WorkshopProxyOptions(upstream.Port), ct);

        string[] badOrigins =
        [
            "http://localhost:80.attacker.example",
            "http://" + "localhost:3000" + "@attacker.example",
            "http://localhost:3000/path",
            "http://localhost:0",
            "http://localhost:70000",
        ];
        foreach (var badOrigin in badOrigins)
        {
            var raw = string.Create(CultureInfo.InvariantCulture, $"OPTIONS /e/ HTTP/1.1\r\nHost: 127.0.0.1:{handle.PostHogPort}\r\nOrigin: {badOrigin}\r\nConnection: close\r\n\r\n");
            var (status, resp) = await SendRawAsync(handle.PostHogPort, raw, ct);
            Assert.Equal(204, status);
            Assert.DoesNotContain("Access-Control-Allow-Origin", resp, StringComparison.OrdinalIgnoreCase);
        }

        var goodCors = string.Create(CultureInfo.InvariantCulture, $"OPTIONS /e/ HTTP/1.1\r\nHost: 127.0.0.1:{handle.PostHogPort}\r\nOrigin: http://localhost:3000\r\nConnection: close\r\n\r\n");
        var (corsStatus, corsResp) = await SendRawAsync(handle.PostHogPort, goodCors, ct);
        Assert.Equal(204, corsStatus);
        Assert.Contains("Access-Control-Allow-Origin: http://localhost:3000", corsResp, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task PostHog_rejects_bad_host_and_handles_truncated_gzip()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        var proxy = new LoopbackWorkshopProxy(TimeProvider.System);
        await using var handle = await proxy.Start(new WorkshopProxyOptions(upstream.Port), ct);

        var badHost = string.Create(CultureInfo.InvariantCulture, $"POST /e/ HTTP/1.1\r\nHost: evil.example:{handle.PostHogPort}\r\nContent-Length: 2\r\nConnection: close\r\n\r\n{{}}");
        Assert.Equal(403, (await SendRawAsync(handle.PostHogPort, badHost, ct)).Status);

        using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false, UseCookies = false });
        using var truncReq = new HttpRequestMessage(HttpMethod.Post, new Uri($"{handle.PostHogUrl}/e/"))
        {
            Content = new ByteArrayContent([0x1F, 0x8B, 0x08, 0x00]),
        };
        truncReq.Content.Headers.ContentEncoding.Add("gzip");
        using var truncResp = await client.SendAsync(truncReq, ct);
        Assert.Equal(HttpStatusCode.OK, truncResp.StatusCode);
        Assert.Empty(handle.PostHogEventsSnapshot());
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Rejects_non_loopback_upstream_forwards_zero_content_length_and_scrubs_encoded_query_param()
    {
        var ct = TestContext.Current.CancellationToken;
        var proxy = new LoopbackWorkshopProxy(TimeProvider.System);
        _ = await Assert.ThrowsAsync<ArgumentException>(() => proxy.Start(new WorkshopProxyOptions(8080, UpstreamHost: "evil.example"), ct).AsTask());
        _ = await Assert.ThrowsAsync<ArgumentException>(() => proxy.Start(new WorkshopProxyOptions(8080, UpstreamHost: "127.0.0.1\r\nX-Inject: 1"), ct).AsTask());

        await using var upstream = new UpstreamTestServer();
        await using var handle = await proxy.Start(new WorkshopProxyOptions(upstream.Port), ct);
        using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false, UseCookies = false });

        using var emptyPost = new HttpRequestMessage(HttpMethod.Post, new Uri($"{handle.FrontDoorUrl}/api/empty"))
        {
            Content = new ByteArrayContent([]),
        };
        emptyPost.Headers.Add("Cookie", $"__sindri_workshop={handle.Token}");
        using var postResp = await client.SendAsync(emptyPost, ct);
        Assert.Equal(HttpStatusCode.OK, postResp.StatusCode);
        Assert.Equal("0", upstream.Requests[0].Headers["Content-Length"]);

        using var encodedReq = new HttpRequestMessage(HttpMethod.Get, new Uri($"{handle.FrontDoorUrl}/api/check?%61pi_key=topsecretvalue"));
        encodedReq.Headers.Add("Cookie", $"__sindri_workshop={handle.Token}");
        using var encodedResp = await client.SendAsync(encodedReq, ct);
        Assert.Equal(HttpStatusCode.OK, encodedResp.StatusCode);

        var traffic = await WaitForTrafficAsync(handle, minCount: 2, ct);
        var recorded = traffic[^1];
        Assert.DoesNotContain("topsecretvalue", recorded.Path, StringComparison.Ordinal);
        Assert.Contains("[REDACTED:secret-name]", recorded.Path, StringComparison.Ordinal);
    }

    private static async Task<IReadOnlyList<WorkshopTrafficEntry>> WaitForTrafficAsync(WorkshopProxyHandle handle, int minCount, CancellationToken ct)
    {
        for (var i = 0; i < 200; i++)
        {
            var snapshot = handle.TrafficSnapshot();
            if (snapshot.Count >= minCount)
            {
                return snapshot;
            }

            await Task.Delay(10, ct);
        }

        return handle.TrafficSnapshot();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task SocketTracker_completes_fast_tasks_without_leaking_and_drains_cleanly()
    {
        var tracker = new SocketTracker();
        for (var i = 0; i < 50; i++)
        {
            tracker.RunTracked(static () => Task.CompletedTask);
        }

        await tracker.CloseAllAndDrainAsync();
        var ran = 0;
        tracker.RunTracked(() =>
        {
            _ = Interlocked.Increment(ref ran);
            return Task.CompletedTask;
        });
        await tracker.CloseAllAndDrainAsync();
        Assert.True(ran <= 1);
    }

    private static Task<(int Status, string Response)> SendRawAsync(int port, string rawRequest, CancellationToken ct) =>
        SendRawAsync(port, rawRequest, halfCloseSend: false, ct);

    private static async Task<(int Status, string Response)> SendRawAsync(int port, string rawRequest, bool halfCloseSend, CancellationToken ct)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, port, ct);
        var stream = tcp.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(rawRequest), ct);
        await stream.FlushAsync(ct);
        if (halfCloseSend)
        {
            tcp.Client.Shutdown(SocketShutdown.Send);
        }

        using var reader = new StreamReader(stream, Encoding.ASCII);
        var response = await reader.ReadToEndAsync(ct);
        var firstLineEnd = response.IndexOf("\r\n", StringComparison.Ordinal);
        var statusLine = firstLineEnd >= 0 ? response[..firstLineEnd] : response;
        var parts = statusLine.Split(' ');
        var status = parts.Length >= 2 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var code) ? code : 0;
        return (status, response);
    }
}
