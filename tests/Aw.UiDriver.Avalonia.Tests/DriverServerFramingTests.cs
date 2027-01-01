using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Aw.UiDriver.Core.Protocol;

namespace Aw.UiDriver.Avalonia.Tests;

/// <summary>HTTP/1.1 framing, auth-before-body, guard limits, and idle-socket timeout tests through <see cref="DriverServer.Start"/>.</summary>
public sealed class DriverServerFramingTests : IAsyncLifetime
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("aw-uidriver-framing-");
    private DriverServer? _server;
    private DriverFiles? _files;
    private HttpClient? _http;
    private int _port;

    public async ValueTask InitializeAsync()
    {
        var screen = await TestScreen.OpenAsync();
        _files = DriverFiles.Create(_directory.FullName);
        _server = DriverServer.Start(new DriverHost(() => screen.Window, TimeProvider.System), _files.Secret);
        Assert.NotNull(_server);
        _port = new Uri(_server.Origin).Port;
        _http = new HttpClient { BaseAddress = new Uri(_server.Origin) };
    }

    public async ValueTask DisposeAsync()
    {
        _http?.Dispose();
        if (_server is not null)
        {
            await _server.DisposeAsync();
        }

        _files?.Remove();
        _directory.Delete(recursive: true);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task Rejects_headers_exceeding_max_header_bytes()
    {
        var prefix = $"GET /v1/ping HTTP/1.1\r\nHost: 127.0.0.1:{PortText}\r\n{DriverEndpoint.TokenHeader}: {_files!.Secret}\r\nX-Pad: ";
        var padLength = LoopbackHttp.MaxHeaderBytes - prefix.Length + 1;
        var oversized = prefix + new string('a', padLength) + "\r\n\r\n";

        var line = await SendRawAndReadFirstLineAsync(oversized, TestContext.Current.CancellationToken);
        using var ping = await PingAsync();

        Assert.Equal((400, HttpStatusCode.OK), (StatusOf(line), ping.StatusCode));
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task Rejects_oversized_content_length_and_chunked_body_without_100_continue()
    {
        var overLimit = (LoopbackHttp.MaxBodyBytes + 1).ToString(CultureInfo.InvariantCulture);
        var tooLargeFixed = $"POST /v1/tree HTTP/1.1\r\nHost: 127.0.0.1:{PortText}\r\n{DriverEndpoint.TokenHeader}: {_files!.Secret}\r\nExpect: 100-continue\r\nContent-Length: {overLimit}\r\n\r\n";
        var fixedLine = await SendRawAndReadFirstLineAsync(tooLargeFixed, TestContext.Current.CancellationToken);

        var chunkHex = (LoopbackHttp.MaxBodyBytes + 1).ToString("x", CultureInfo.InvariantCulture);
        var tooLargeChunked = $"POST /v1/tree HTTP/1.1\r\nHost: 127.0.0.1:{PortText}\r\n{DriverEndpoint.TokenHeader}: {_files.Secret}\r\nTransfer-Encoding: chunked\r\n\r\n{chunkHex}\r\n";
        var chunkedLine = await SendRawAndReadFirstLineAsync(tooLargeChunked, TestContext.Current.CancellationToken);

        Assert.Equal((400, 400), (StatusOf(fixedLine), StatusOf(chunkedLine)));
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task Rejects_duplicate_singleton_headers_and_unsupported_transfer_encoding()
    {
        var ct = TestContext.Current.CancellationToken;
        var dupLength = await SendRawAndReadFirstLineAsync($"POST /v1/tree HTTP/1.1\r\nHost: 127.0.0.1:{PortText}\r\n{DriverEndpoint.TokenHeader}: {_files!.Secret}\r\nContent-Length: 2\r\nContent-Length: 2\r\n\r\n{{}}", ct);
        var dupTe = await SendRawAndReadFirstLineAsync($"POST /v1/tree HTTP/1.1\r\nHost: 127.0.0.1:{PortText}\r\n{DriverEndpoint.TokenHeader}: {_files.Secret}\r\nTransfer-Encoding: chunked\r\nTransfer-Encoding: chunked\r\n\r\n0\r\n\r\n", ct);
        var dupToken = await SendRawAndReadFirstLineAsync($"GET /v1/ping HTTP/1.1\r\nHost: 127.0.0.1:{PortText}\r\n{DriverEndpoint.TokenHeader}: wrong\r\n{DriverEndpoint.TokenHeader}: {_files.Secret}\r\n\r\n", ct);
        var badTe = await SendRawAndReadFirstLineAsync($"POST /v1/tree HTTP/1.1\r\nHost: 127.0.0.1:{PortText}\r\n{DriverEndpoint.TokenHeader}: {_files.Secret}\r\nExpect: 100-continue\r\nTransfer-Encoding: gzip\r\n\r\n", ct);

        Assert.Equal([400, 400, 400, 400], [StatusOf(dupLength), StatusOf(dupTe), StatusOf(dupToken), StatusOf(badTe)]);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task Unauthenticated_post_with_expect_continue_and_large_body_is_refused_immediately()
    {
        var request = $"POST /v1/tree HTTP/1.1\r\nHost: 127.0.0.1:{PortText}\r\nContent-Length: {LoopbackHttp.MaxBodyBytes.ToString(CultureInfo.InvariantCulture)}\r\nExpect: 100-continue\r\n\r\n";
        var elapsed = Stopwatch.StartNew();
        var line = await SendRawAndReadFirstLineAsync(request, TestContext.Current.CancellationToken);
        elapsed.Stop();

        Assert.Equal(401, StatusOf(line));
        Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(1), string.Create(CultureInfo.InvariantCulture, $"Unauthenticated 401 took {elapsed.Elapsed.TotalMilliseconds:F0} ms"));
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task Idle_tcp_socket_does_not_stall_ping_and_times_out()
    {
        using var idle = new TcpClient();
        await idle.ConnectAsync(IPAddress.Loopback, _port, TestContext.Current.CancellationToken);
        await using var idleStream = idle.GetStream();

        var pingElapsed = Stopwatch.StartNew();
        using var ping = await PingAsync();
        pingElapsed.Stop();

        Assert.Equal(HttpStatusCode.OK, ping.StatusCode);
        Assert.True(pingElapsed.Elapsed < TimeSpan.FromSeconds(1), string.Create(CultureInfo.InvariantCulture, $"Ping stalled behind idle socket for {pingElapsed.Elapsed.TotalMilliseconds:F0} ms"));

        var readBuffer = new byte[16];
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        wait.CancelAfter(TimeSpan.FromSeconds(6));
        var read = await idleStream.ReadAsync(readBuffer, wait.Token);
        Assert.Equal(0, read);
    }

    private string PortText => _port.ToString(CultureInfo.InvariantCulture);

    private static int StatusOf(string statusLine) => int.Parse(statusLine.Split(' ')[1], CultureInfo.InvariantCulture);

    private async Task<HttpResponseMessage> PingAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/ping");
        request.Headers.Add(DriverEndpoint.TokenHeader, _files!.Secret);
        return await _http!.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task<string> SendRawAndReadFirstLineAsync(string rawRequest, CancellationToken cancellationToken)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, _port, cancellationToken);
        await using var stream = tcp.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(rawRequest), cancellationToken);
        using var reader = new StreamReader(stream, Encoding.ASCII);
        var line = await reader.ReadLineAsync(cancellationToken);
        Assert.NotNull(line);
        return line;
    }
}
