using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Host.Server;
using Aw.Sindri.Tests.Callers;
using Aw.Sindri.Tests.Ledger;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// One control plane per test class for the remote port tests: real adapters in a temp home, Sindri's own loopback port and the remote port on a free one,
/// through the pipeline Program runs. <see cref="Owner"/> calls Sindri's port as the human; <see cref="Remote"/> calls the remote port and sends nothing by
/// itself, so each test chooses its credential, Origin and Host.
/// </summary>
public sealed class RemoteHost : IAsyncLifetime
{
    private readonly TempHome _home = new();
    private WebApplication? _app;
    private int _devices;

    /// <summary>The human's token this host holds.</summary>
    public HumanToken Token { get; } = new("token-of-this-start");

    public int RemotePort { get; } = TestPort.Free();

    /// <summary>The paired-device store in place of the SQLite one, for a test that makes a read fail.</summary>
    internal IPairedDeviceStore? Store { get; init; }

    /// <summary>Service replacements a test class adds, for a port whose real adapter would start something on this machine.</summary>
    internal Action<IServiceCollection>? More { get; init; }

    public WebApplication App => _app ?? throw new InvalidOperationException("the host isn't started");

    public HttpClient Owner { get; private set; } = new();

    public HttpClient Remote { get; private set; } = new();

    /// <summary>This host's install id.</summary>
    public string InstallId { get; private set; } = string.Empty;

    public string RemoteOrigin => string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{RemotePort}");

    public async ValueTask InitializeAsync()
    {
        _app = await CallerHost.Start(n => n switch { "AW_SINDRI_HOME" => _home.Path, RemotePorts.Variable => RemotePort.ToString(CultureInfo.InvariantCulture), _ => null }, Token, MapEchoSocket,
            services =>
            {
                _ = Store is null ? services : services.AddSingleton(Store);
                _ = services.AddHostedService<ProjectorHost>();   // as serve does: without it the views stay behind the first append, and every command that reads them waits 2 s for a 503 (#7575)
                More?.Invoke(services);
            });
        InstallId = (await _app.Services.GetRequiredService<IPairedDeviceStore>().InstallKey(CancellationToken.None)).Value;
        Owner = new HttpClient { BaseAddress = new Uri(_app.Urls.First()), Timeout = TimeSpan.FromSeconds(15) };
        // why: no cookie container and no redirects, so a test sees exactly the headers it sent and the ones that came back
        Remote = new HttpClient(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false }) { BaseAddress = new Uri(RemoteOrigin), Timeout = TimeSpan.FromSeconds(15) };
    }

    public async ValueTask DisposeAsync()
    {
        Owner.Dispose();
        Remote.Dispose();
        if (_app is not null)
        {
            await _app.StopAsync(CancellationToken.None);
            await _app.DisposeAsync();
        }

        _home.Dispose();
    }

    /// <summary>The owner turns remote access on ('sindri remote on').</summary>
    internal async Task<Answer> On() => await Owner.Ask(CallerRequests.Post("/sindri/remote/on", json: null, CallerRequests.Human(Token.Value)));

    /// <summary>The owner turns remote access off ('sindri remote off').</summary>
    internal async Task<Answer> Off() => await Owner.Ask(CallerRequests.Post("/sindri/remote/off", json: null, CallerRequests.Human(Token.Value)));

    /// <summary>The owner mints a pair code ('sindri remote pair') and answers the code.</summary>
    public async Task<string> MintCode()
    {
        var minted = await Owner.Ask(CallerRequests.Post("/sindri/remote/pair-codes", json: null, CallerRequests.Human(Token.Value)));
        Assert.Equal(HttpStatusCode.OK, minted.Status);
        return System.Text.Json.JsonDocument.Parse(minted.Body).RootElement.GetProperty("code").GetString() ?? throw new InvalidOperationException("no code in the answer");
    }

    /// <summary>
    /// A paired device straight from the store, with a credential this test knows: most tests are about what a paired device may do, not about the pairing
    /// exchange, and the exchange is capped at 10 a minute.
    /// </summary>
    public async Task<(DeviceId Id, string Credential)> Device(string name = "phone")
    {
        var ct = TestContext.Current.CancellationToken;
        var store = App.Services.GetRequiredService<IPairedDeviceStore>();
        var number = Interlocked.Increment(ref _devices).ToString(CultureInfo.InvariantCulture);
        var (code, credential) = ($"test-code-{number}", $"test-credential-{number}-of-this-host");
        _ = (await store.Mint(RemoteSecrets.Hash(code), RemoteSecrets.CodeLife, "human:cli", ct)).Value;
        var device = (await store.Pair(RemoteSecrets.Hash(code), RemoteSecrets.Hash(credential), name, ct)).Value.Device ?? throw new InvalidOperationException("the test code didn't pair");
        return (device.Id, credential);
    }

    /// <summary>The owner revokes <paramref name="device"/> ('sindri remote revoke').</summary>
    internal async Task<Answer> Revoke(DeviceId device) =>
        await Owner.Ask(CallerRequests.Post($"/sindri/remote/devices/{device.Value}/revoke", json: null, CallerRequests.Human(Token.Value)));

    /// <summary>The headers of a call with the device's credential as a bearer.</summary>
    public static (string Name, string Value)[] Bearer(string credential) => [("Authorization", "Bearer " + credential)];

    /// <summary>The headers the page under /app adds to a pairing request: its own Origin and the marker.</summary>
    public (string Name, string Value)[] Page() => [("Origin", RemoteOrigin), (RemoteRequestRules.MarkerHeader, RemoteRequestRules.MarkerValue)];

    /// <summary>Asks for a socket ticket as the device, the way the page does before it opens a WebSocket.</summary>
    public async Task<string> Ticket(string credential, string path)
    {
        var issued = await Remote.Ask(CallerRequests.Post("/app/ticket", System.Text.Json.JsonSerializer.Serialize(new { path }), [.. Bearer(credential), ("Origin", RemoteOrigin)]));
        Assert.Equal(HttpStatusCode.OK, issued.Status);
        return System.Text.Json.JsonDocument.Parse(issued.Body).RootElement.GetProperty("ticket").GetString() ?? throw new InvalidOperationException("no ticket in the answer");
    }

    /// <summary>Whether something accepts a TCP connection on the remote port.</summary>
    public async Task<bool> RemotePortAnswers()
    {
        using var client = new TcpClient(AddressFamily.InterNetwork);
        try
        {
            await client.ConnectAsync(IPAddress.Loopback, RemotePort, TestContext.Current.CancellationToken);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    /// <summary>A test-only WebSocket route that echoes until the request is aborted: what a revoke has to end. It sits under /sindri, so the remote gate asks it for a credential like any route.</summary>
    // Test routes: an echo socket and a write that are open to a paired device by metadata, and a read nobody marked.
    private static void MapEchoSocket(WebApplication app)
    {
        _ = app.MapPost("/sindri/test/write", static () => Results.Ok()).WithMetadata(Host.Remote.RemoteAllowed.Instance);
        _ = app.MapGet("/sindri/test/unmarked", static () => Results.Ok());
        _ = app.MapGet("/sindri/test/echo", async context =>
        {
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            var buffer = new byte[256];
            while (socket.State == WebSocketState.Open)
            {
                var read = await socket.ReceiveAsync(buffer, context.RequestAborted);
                if (read.MessageType == WebSocketMessageType.Close)
                {
                    break;
                }

                await socket.SendAsync(buffer.AsMemory(0, read.Count), WebSocketMessageType.Text, endOfMessage: true, context.RequestAborted);
            }
        }).WithMetadata(Host.Remote.RemoteAllowed.Instance);
    }
}
