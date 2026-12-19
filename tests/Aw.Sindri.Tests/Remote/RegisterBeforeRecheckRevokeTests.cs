using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Tests.Callers;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// Revoke on a real listener (REQ-14, R5-03; model specs/tla/RemotePairing): the revoke commits, then cancels what the device has open; a connection
/// registers before it re-reads the revoke mark, so an open socket and an open stream end within the test's wait and the next request is a 401.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RegisterBeforeRecheckRevokeTests(RemoteHost host) : IClassFixture<RemoteHost>
{
    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task A_revoke_closes_the_devices_open_socket_and_refuses_its_next_request()
    {
        _ = await host.On();
        var (id, credential) = await host.Device();
        var (other, otherCredential) = await host.Device("laptop");
        using var socket = await Connect(credential);
        using var untouched = await Connect(otherCredential);
        await Echo(socket, "before");

        var revoked = await host.Revoke(id);

        Assert.Equal(HttpStatusCode.OK, revoked.Status);
        Assert.Equal(1, JsonDocument.Parse(revoked.Body).RootElement.GetProperty("closed").GetInt32());
        await AssertEnds(socket);
        await Echo(untouched, "the other device goes on");
        var next = await host.Remote.Ask(CallerRequests.Get("/sindri/status", RemoteHost.Bearer(credential)));
        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (next.Status, next.Code));
        Assert.Equal(HttpStatusCode.OK, (await host.Remote.Ask(CallerRequests.Get("/sindri/status", RemoteHost.Bearer(otherCredential)))).Status);
        Assert.NotEqual(id, other);
    }

    [Fact]
    public async Task A_revoked_device_cannot_open_a_socket()
    {
        _ = await host.On();
        var (id, credential) = await host.Device();
        _ = await host.Revoke(id);

        var refused = await Assert.ThrowsAsync<WebSocketException>(() => Connect(credential));

        Assert.Contains("401", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_socket_needs_the_pages_own_origin_with_a_cookie()
    {
        _ = await host.On();
        var (_, credential) = await host.Device();

        var noOrigin = await Assert.ThrowsAsync<WebSocketException>(() => Connect(credential, origin: null));
        var foreign = await Assert.ThrowsAsync<WebSocketException>(() => Connect(credential, origin: "http://127.0.0.1:3000"));

        Assert.Contains("403", noOrigin.Message, StringComparison.Ordinal);
        Assert.Contains("403", foreign.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_native_client_opens_a_socket_with_its_credential_in_a_header_and_no_origin()
    {
        _ = await host.On();
        var (id, credential) = await host.Device("desktop app");
        using var bearer = await ConnectWithHeader("Authorization", "Bearer " + credential);
        using var appHeader = await ConnectWithHeader("X-Sindri-Token", credential);
        await Echo(bearer, "bearer");
        await Echo(appHeader, "the app's header");

        var revoked = await host.Revoke(id);

        Assert.Equal(2, JsonDocument.Parse(revoked.Body).RootElement.GetProperty("closed").GetInt32());
        await AssertEnds(bearer);
        await AssertEnds(appHeader);
    }

    [Fact]
    public async Task A_revoke_ends_the_devices_open_event_stream()
    {
        _ = await host.On();
        var ct = TestContext.Current.CancellationToken;
        var (id, credential) = await host.Device();
        using var response = await host.Remote.SendAsync(CallerRequests.Get("/sindri/events", RemoteHost.Bearer(credential)), HttpCompletionOption.ResponseHeadersRead, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var stream = await response.Content.ReadAsStreamAsync(ct);

        _ = await host.Revoke(id);

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(_wait);
        var buffer = new byte[4096];
        try
        {
            while (await stream.ReadAsync(buffer, limit.Token) > 0)
            {
                // drain what the stream had sent before the revoke
            }
        }
        catch (Exception e) when (e is IOException or HttpRequestException)
        {
            // an aborted connection: the stream ended, which is the claim
        }

        Assert.False(limit.IsCancellationRequested, "the event stream was still open 10 seconds after the revoke");
    }

    [Fact]
    public async Task Off_ends_every_open_socket_closes_the_port_and_on_opens_it_again_with_the_devices_kept()
    {
        _ = await host.On();
        var (_, credential) = await host.Device();
        using var socket = await Connect(credential);
        await Echo(socket, "before");

        var off = await host.Off();

        Assert.Equal(HttpStatusCode.OK, off.Status);
        Assert.False(JsonDocument.Parse(off.Body).RootElement.GetProperty("listening").GetBoolean());
        await AssertEnds(socket);
        Assert.False(await host.RemotePortAnswers());
        var minted = await host.Owner.Ask(CallerRequests.Post("/sindri/remote/pair-codes", json: null, CallerRequests.Human(host.Token.Value)));
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "SND-REMOTE-004"), (minted.Status, minted.Code));

        var on = await host.On();

        Assert.True(JsonDocument.Parse(on.Body).RootElement.GetProperty("listening").GetBoolean());
        Assert.True(await host.RemotePortAnswers());
        Assert.Equal(HttpStatusCode.OK, (await host.Remote.Ask(CallerRequests.Get("/sindri/status", RemoteHost.Bearer(credential)))).Status);
    }

    private async Task<ClientWebSocket> Connect(string credential, string? origin = "")
    {
        var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Cookie", host.CookieName + "=" + credential);
        if ((origin?.Length == 0 ? host.RemoteOrigin : origin) is { } sent)
        {
            socket.Options.SetRequestHeader("Origin", sent);
        }

        try
        {
            await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{host.RemotePort}/sindri/test/echo"), TestContext.Current.CancellationToken);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private async Task<ClientWebSocket> ConnectWithHeader(string name, string value)
    {
        var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader(name, value);
        try
        {
            await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{host.RemotePort}/sindri/test/echo"), TestContext.Current.CancellationToken);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static async Task Echo(ClientWebSocket socket, string text)
    {
        var ct = TestContext.Current.CancellationToken;
        await socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, endOfMessage: true, ct);
        var buffer = new byte[256];
        var read = await socket.ReceiveAsync(buffer, ct);
        Assert.Equal(text, Encoding.UTF8.GetString(buffer, 0, read.Count));
    }

    // The server aborts the connection, so the client sees a close frame, an abort or an error: all three mean the socket ended.
    private static async Task AssertEnds(ClientWebSocket socket)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(_wait);
        try
        {
            var read = await socket.ReceiveAsync(new byte[256], limit.Token);
            Assert.Equal(WebSocketMessageType.Close, read.MessageType);
        }
        catch (WebSocketException)
        {
            // aborted under the socket
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        {
            Assert.Fail("the socket was still open 10 seconds after the revoke");
        }
    }
}
