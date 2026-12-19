using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Tests.Callers;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// A page's sockets open with a one-use ticket offered as a subprotocol (a browser can put no header on a WebSocket), a native client's with its header. Revoke on a real listener (REQ-14, R5-03; model specs/tla/RemotePairing): the revoke commits, then cancels what the device has open; a connection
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
        var ticket = await host.Ticket(credential, EchoPath);   // issued while the device was still paired
        _ = await host.Revoke(id);

        var refused = await Assert.ThrowsAsync<WebSocketException>(() => ConnectWithTicket(ticket));
        var header = await Assert.ThrowsAsync<WebSocketException>(() => ConnectWithHeader("Authorization", "Bearer " + credential));
        var newTicket = await host.Remote.Ask(CallerRequests.Post("/app/ticket", """{"path":"/sindri/test/echo"}""", RemoteHost.Bearer(credential)));

        Assert.Contains("401", header.Message, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (newTicket.Status, newTicket.Code));

        Assert.Contains("401", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_ticket_opens_one_socket_on_its_own_path_and_only_from_this_pages_origin()
    {
        _ = await host.On();
        var (_, credential) = await host.Device();
        var forOtherPath = await host.Ticket(credential, "/sindri/sessions/claude-code/abc/terminal");
        var forOtherOrigin = await host.Ticket(credential, EchoPath);
        var good = await host.Ticket(credential, EchoPath);

        var wrongPath = await Assert.ThrowsAsync<WebSocketException>(() => ConnectWithTicket(forOtherPath));
        var foreign = await Assert.ThrowsAsync<WebSocketException>(() => ConnectWithTicket(forOtherOrigin, origin: "http://127.0.0.1:3000"));
        var unknown = await Assert.ThrowsAsync<WebSocketException>(() => ConnectWithTicket("not-a-ticket"));
        var none = await Assert.ThrowsAsync<WebSocketException>(() => ConnectWithHeader("Origin", host.RemoteOrigin));
        using var socket = await ConnectWithTicket(good);
        await Echo(socket, "through a ticket");
        var reused = await Assert.ThrowsAsync<WebSocketException>(() => ConnectWithTicket(good));

        Assert.Contains("401", wrongPath.Message, StringComparison.Ordinal);
        Assert.Contains("403", foreign.Message, StringComparison.Ordinal);   // the Origin rule holds on a real upgrade request
        Assert.Contains("401", unknown.Message, StringComparison.Ordinal);
        Assert.Contains("401", none.Message, StringComparison.Ordinal);
        Assert.Contains("401", reused.Message, StringComparison.Ordinal);
        Assert.Equal(RemoteRequestRules.SocketProtocol, socket.SubProtocol);
    }

    [Fact]
    public async Task A_ticket_is_issued_to_a_paired_device_only_and_never_put_in_a_url()
    {
        _ = await host.On();
        var (_, credential) = await host.Device();

        var noDevice = await host.Remote.Ask(CallerRequests.Post("/app/ticket", """{"path":"/sindri/test/echo"}"""));
        var withQuery = await host.Remote.Ask(CallerRequests.Post("/app/ticket", """{"path":"/sindri/test/echo?ticket=1"}""", RemoteHost.Bearer(credential)));
        var asOwner = await host.Owner.Ask(CallerRequests.Post("/app/ticket", """{"path":"/sindri/test/echo"}""", CallerRequests.Human(host.Token.Value)));
        var ticket = await host.Ticket(credential, EchoPath);
        var inUrl = await Assert.ThrowsAsync<WebSocketException>(async () =>
        {
            using var socket = new ClientWebSocket();
            socket.Options.SetRequestHeader("Origin", host.RemoteOrigin);
            await socket.ConnectAsync(EchoOn(host.RemoteOrigin, "?ticket=" + ticket), TestContext.Current.CancellationToken);
        });

        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (noDevice.Status, noDevice.Code));
        Assert.Equal(HttpStatusCode.BadRequest, withQuery.Status);
        Assert.NotEqual(HttpStatusCode.OK, asOwner.Status);
        Assert.Contains("401", inUrl.Message, StringComparison.Ordinal);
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

    private const string EchoPath = "/sindri/test/echo";

    private static Uri EchoOn(string origin, string query = "") => new(origin.Replace("http://", "ws://", StringComparison.Ordinal) + EchoPath + query);

    // The page's way in: a ticket asked for with the credential, then offered beside 'sindri' as a subprotocol, with the page's Origin.
    private async Task<ClientWebSocket> Connect(string credential) => await ConnectWithTicket(await host.Ticket(credential, EchoPath));

    private async Task<ClientWebSocket> ConnectWithTicket(string ticket, string? origin = null)
    {
        var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Origin", origin ?? host.RemoteOrigin);
        socket.Options.AddSubProtocol(RemoteRequestRules.SocketProtocol);
        socket.Options.AddSubProtocol(RemoteRequestRules.TicketProtocolPrefix + ticket);
        try
        {
            await socket.ConnectAsync(EchoOn(host.RemoteOrigin), TestContext.Current.CancellationToken);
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
            await socket.ConnectAsync(EchoOn(host.RemoteOrigin), TestContext.Current.CancellationToken);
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
