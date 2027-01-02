using System.Globalization;
using System.Net.Sockets;
using System.Text;
using Aw.Workshop.Core.Proxy;
using Aw.Workshop.Infrastructure.Proxy;

namespace Aw.Workshop.Tests.Proxy;

/// <summary>1xx answers: the proxy must never end a request on one of them.</summary>
public sealed class WorkshopProxyInterimResponseTests
{
    [Fact, Trait("Lane", "integration")]
    public async Task Expect_100_continue_is_answered_before_the_body_and_the_final_answer_arrives()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        await using var handle = await new LoopbackWorkshopProxy(TimeProvider.System).Start(new WorkshopProxyOptions(upstream.Port), ct);
        using var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", handle.ProxyPort, ct);
        var stream = client.GetStream();

        await stream.WriteAsync(Head(handle, "POST", "/upload", "Expect: 100-continue\r\nContent-Length: 5\r\n"), ct);
        var interim = new byte["HTTP/1.1 100 Continue\r\n\r\n".Length];
        await stream.ReadExactlyAsync(interim, ct);
        Assert.Equal("HTTP/1.1 100 Continue\r\n\r\n", Encoding.ASCII.GetString(interim));

        await stream.WriteAsync("hello"u8.ToArray(), ct);
        var answer = await ReadToEnd(stream, ct);

        Assert.StartsWith("HTTP/1.1 200 OK", answer, StringComparison.Ordinal);
        Assert.EndsWith("echo:hello", answer, StringComparison.Ordinal);
        Assert.False(Assert.Single(upstream.Requests).Headers.ContainsKey("Expect"));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Early_hints_pass_through_and_the_final_answer_follows()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        await using var handle = await new LoopbackWorkshopProxy(TimeProvider.System).Start(new WorkshopProxyOptions(upstream.Port), ct);
        using var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", handle.ProxyPort, ct);
        var stream = client.GetStream();

        await stream.WriteAsync(Head(handle, "GET", "/early", string.Empty), ct);
        var answer = await ReadToEnd(stream, ct);

        Assert.StartsWith("HTTP/1.1 103 Early Hints\r\nLink: </app.css>; rel=preload\r\n\r\nHTTP/1.1 200 OK", answer, StringComparison.Ordinal);
        Assert.EndsWith("ok:GET:/early", answer, StringComparison.Ordinal);
        Assert.Equal(200, Assert.Single(handle.TrafficSnapshot()).Status);
    }

    private static byte[] Head(WorkshopProxyHandle handle, string method, string path, string extra) =>
        Encoding.ASCII.GetBytes(string.Create(
            CultureInfo.InvariantCulture,
            $"{method} {path} HTTP/1.1\r\nHost: localhost:{handle.ProxyPort}\r\nCookie: __sindri_workshop={handle.Token}\r\nConnection: close\r\n{extra}\r\n"));

    private static async Task<string> ReadToEnd(NetworkStream stream, CancellationToken ct)
    {
        using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
        return await reader.ReadToEndAsync(ct);
    }
}
