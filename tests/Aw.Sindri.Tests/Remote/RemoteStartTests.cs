using Aw.Sindri.Contracts.Routes;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Host.Remote;
using Aw.Sindri.Tests.Callers;
using Aw.Sindri.Tests.Ledger;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// Serve's start, 'remote off' and 'remote on' landing in the middle of each other (issue 5561; model: specs/tla/RemoteSwitch). Off means that nothing listens, so each
/// test ends with a real TCP connect on the real listener. A hook holds the port's open or close, which puts the second call exactly inside the first.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RemoteStartTests : IAsyncLifetime
{
    private static readonly HumanToken _token = new("token-of-this-start");
    private static readonly TimeSpan _headStart = TimeSpan.FromSeconds(1);   // long enough for a call that doesn't wait its turn to finish inside the other one

    private readonly TempHome _home = new();
    private readonly int _port = TestPort.Free();
    private WebApplication? _app;
    private HttpClient _owner = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Address => "127.0.0.1:" + _port.ToString(CultureInfo.InvariantCulture);

    private HookedListener Listener { get => field ?? throw new InvalidOperationException("the host isn't started"); set; }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        _owner.Dispose();
        if (_app is not null)
        {
            await _app.StopAsync(CancellationToken.None);
            await _app.DisposeAsync();
        }

        _home.Dispose();
    }

    [Fact]
    public async Task After_off_a_connect_is_refused_and_after_on_it_is_accepted()
    {
        await (await Host()).Opened;
        Assert.True(await Connects());
        using var idle = new TcpClient();
        await idle.ConnectAsync(IPAddress.Loopback, _port, Ct);   // a connection left open doesn't keep the port

        Assert.Equal(HttpStatusCode.OK, (await Turn("off", Ct)).Status);
        Assert.False(await Connects());

        Assert.Equal(HttpStatusCode.OK, (await Turn("on", Ct)).Status);
        Assert.True(await Connects());
    }

    [Fact]
    public async Task While_the_start_opens_the_port_status_names_it_opening_and_no_longer_once_it_is_open()
    {
        var hold = new Hold();
        var start = await Host(opening: hold.Wait);
        await hold.Reached;

        var early = await OpeningCode();
        hold.Release();
        await start.Opened;

        Assert.Equal(("SND-REMOTE-024", null), (early, await OpeningCode()));
    }

    [Fact]
    public async Task Off_while_the_start_is_opening_the_port_leaves_it_closed()
    {
        var hold = new Hold();
        var start = await Host(opening: hold.Wait);
        await hold.Reached;

        var off = Turn("off", Ct);
        _ = await Task.WhenAny(off, Task.Delay(_headStart, Ct));
        hold.Release();
        await start.Opened;

        Assert.Equal(HttpStatusCode.OK, (await off).Status);
        Assert.False(await Connects());
        Assert.Equal((false, false), await Status());
    }

    [Fact]
    public async Task On_while_an_off_is_still_closing_the_port_ends_with_it_open()
    {
        await (await Host()).Opened;
        var hold = new Hold();
        Listener.Closing = hold.Wait;

        var off = Turn("off", Ct);
        await hold.Reached;
        var on = Turn("on", Ct);
        _ = await Task.WhenAny(on, Task.Delay(_headStart, Ct));
        hold.Release();

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), ((await off).Status, (await on).Status));
        Assert.True(await Connects());
        Assert.Equal((true, true), await Status());
    }

    [Fact]
    public async Task A_request_that_arrives_while_off_is_still_closing_the_port_is_refused()
    {
        await (await Host()).Opened;
        var (_, credential) = await Device();
        using var phone = new HttpClient { BaseAddress = new Uri("http://" + Address) };
        Assert.Equal(HttpStatusCode.OK, (await phone.Ask(CallerRequests.Get("/sindri/ping", RemoteHost.Bearer(credential)))).Status);
        var hold = new Hold();
        Listener.Closing = hold.Wait;

        var off = Turn("off", Ct);
        await hold.Reached;   // the port is still open and the ledger still says on
        Assert.True((await Status()).Enabled);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await phone.Ask(CallerRequests.Get("/sindri/ping", RemoteHost.Bearer(credential)))).Status);
        hold.Release();

        Assert.Equal(HttpStatusCode.OK, (await off).Status);
    }

    // Whoever types off may have just lost a phone. Another program holds the ledger's write lock, so every write waits about 10 seconds and then fails.
    [Theory(Timeout = 90_000)]
    [InlineData(false)]
    [InlineData(true)]   // an 'on' holds the command gate and the turn, and waits for the same lock
    public async Task Off_with_a_locked_ledger_closes_the_port_at_once_and_then_says_it_is_not_recorded(bool behindAnOn)
    {
        await (await Host()).Opened;
        var (_, credential) = await Device();
        using var stream = new TcpClient();
        await stream.ConnectAsync(IPAddress.Loopback, _port, Ct);
        await Send(stream, $"GET /sindri/events HTTP/1.1\r\nHost: {Address}\r\nAuthorization: Bearer {credential}\r\n\r\n", "HTTP/1.1 200");
        await using var other = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(_home.Path, "ledger.db"), Pooling = false }.ToString());
        await other.OpenAsync(TestContext.Current.CancellationToken);
        await using var held = other.BeginTransaction(deferred: false);
        var on = behindAnOn ? Turn("on", Ct) : null;
        await Task.Delay(behindAnOn ? _headStart : TimeSpan.Zero, Ct);

        var from = TimeProvider.System.GetTimestamp();
        var off = Turn("off", Ct);
        while (await StillTakesConnects())
        {
            Assert.InRange(TimeProvider.System.GetElapsedTime(from), TimeSpan.Zero, TimeSpan.FromSeconds(2));
            await Task.Delay(25, Ct);
        }

        Assert.False(off.IsCompleted);   // the port is closed, and the answer still waits for the ledger
        await Ended(stream);
        var answer = await off;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, answer.Status);
        Assert.Contains("the next start opens the port again", answer.Body, StringComparison.Ordinal);
        _ = on is null ? null : await on;
        Assert.False(await Connects());
    }

    // The on is past its check and binds the port after the off has closed it. The off's own turn comes after the on's, so the on has to close it again by itself.
    [Fact(Timeout = 90_000)]
    public async Task An_on_that_binds_the_port_after_an_off_came_in_closes_it_again()
    {
        await (await Host()).Opened;
        Assert.Equal(HttpStatusCode.OK, (await Turn("off", Ct)).Status);
        var (binding, closing) = (new Hold(), new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        Listener.BeforeOpen = binding.Wait;
        var on = Turn("on", Ct);
        await binding.Reached;
        await using var other = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(_home.Path, "ledger.db"), Pooling = false }.ToString());
        await other.OpenAsync(TestContext.Current.CancellationToken);
        await using var held = other.BeginTransaction(deferred: false);
        Listener.Closing = _ => Task.FromResult(closing.TrySetResult());

        var off = Turn("off", Ct);
        await closing.Task;
        await Task.Delay(TimeSpan.FromMilliseconds(200), Ct);   // the off's first close has ended
        binding.Release();
        await Task.Delay(TimeSpan.FromSeconds(2), Ct);

        Assert.False(off.IsCompleted);   // it still waits for the ledger
        Assert.False(await Connects());
        Assert.NotEqual(HttpStatusCode.OK, (await on).Status);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await off).Status);
        Assert.False(await Connects());
    }

    // Reads until the server ends the connection.
    private static async Task Ended(TcpClient client)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(TimeSpan.FromSeconds(3));
        var buffer = new byte[4096];
        try
        {
            while (await client.GetStream().ReadAsync(buffer, limit.Token) > 0)
            {
                // what the stream had already sent
            }
        }
        catch (IOException)
        {
            // a reset is an end too
        }
    }

    [Fact]
    public async Task An_off_whose_caller_hangs_up_still_closes_the_port()
    {
        await (await Host()).Opened;
        var closing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Listener.Closing = async ct =>
        {
            closing.SetResult();
            await Task.Delay(TimeSpan.FromSeconds(3), ct);   // time for the server to see that its caller is gone
        };
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        var off = Turn("off", caller.Token);
        await closing.Task;
        await caller.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => off);

        for (var look = 0; look < 150 && await StillTakesConnects(); look++)
        {
            await Task.Delay(100, Ct);
        }

        Assert.False(await Connects());
    }

    [Theory]
    [InlineData("a paired device's event stream that nobody reads")]
    [InlineData("an unpaired caller's request whose body never comes")]
    public async Task Off_with_a_connection_left_open_answers_and_lets_the_next_command_through(string connection)
    {
        await (await Host()).Opened;
        var (device, credential) = await Device();
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, _port, Ct);
        await Send(client, connection.StartsWith("a paired", StringComparison.Ordinal)
            ? $"GET /sindri/events HTTP/1.1\r\nHost: {Address}\r\nAuthorization: Bearer {credential}\r\n\r\n"
            : $"POST /app/pair HTTP/1.1\r\nHost: {Address}\r\nOrigin: http://{Address}\r\n{RemoteRequestRules.MarkerHeader}: {RemoteRequestRules.MarkerValue}\r\nContent-Type: application/json\r\nContent-Length: 100\r\nExpect: 100-continue\r\n\r\n",
            connection.StartsWith("a paired", StringComparison.Ordinal) ? "HTTP/1.1 200" : "HTTP/1.1 100");
        using var local = new TcpClient();   // the same half request on Sindri's own port: the cut is for the remote port only
        await local.ConnectAsync(IPAddress.Loopback, _owner.BaseAddress!.Port, Ct);
        await Send(local, $"POST /app/pair HTTP/1.1\r\nHost: 127.0.0.1\r\n{SindriHeaders.Caller}: human\r\n{SindriHeaders.Terminal}: 1\r\n{SindriHeaders.Token}: {_token.Value}\r\nContent-Type: application/json\r\nContent-Length: 14\r\nExpect: 100-continue\r\n\r\n", "HTTP/1.1 100 Continue\r\n\r\n");
        var closing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Listener.Closing = _ => Task.FromResult(closing.TrySetResult());

        var from = TimeProvider.System.GetTimestamp();
        var off = Turn("off", Ct);
        await closing.Task;
        var next = Turn($"devices/{device.Value}/revoke", Ct);

        Assert.Equal(HttpStatusCode.OK, (await off).Status);
        Assert.InRange(TimeProvider.System.GetElapsedTime(from), TimeSpan.Zero, TimeSpan.FromSeconds(4));
        Assert.Equal(HttpStatusCode.OK, (await next).Status);
        Assert.False(await Connects());
        await Send(local, "{\"code\":\"abc\"}", "HTTP/1.1 404");   // it was still there and got its own answer: no such page on this port
    }

    // The host the API tests use, with the service 'sindri serve' adds and the real listener behind the hooks.
    private async Task<RemoteStart> Host(Func<CancellationToken, Task>? opening = null)
    {
        _app = await CallerHost.Start(n => n switch { "AW_SINDRI_HOME" => _home.Path, RemotePorts.Variable => _port.ToString(CultureInfo.InvariantCulture), _ => null }, _token,
            more: services => _ = services.AddHostedService<RemoteStart>().AddSingleton<IRemoteListener>(sp => Listener =
                new HookedListener(new RemoteListener(sp.GetRequiredService<RemoteEndpointSource>(), sp, sp.GetRequiredService<TimeProvider>(), new RemoteListenerOptions(_port, Named: true))) { BeforeOpen = opening }));
        _owner = new HttpClient { BaseAddress = new Uri(_app.Urls.First()), Timeout = TimeSpan.FromSeconds(60) };
        return _app.Services.GetServices<IHostedService>().OfType<RemoteStart>().Single();
    }

    private async Task<Answer> Turn(string way, CancellationToken cancellationToken)
    {
        using var request = CallerRequests.Post("/sindri/remote/" + way, json: null, CallerRequests.Human(_token.Value));
        using var response = await _owner.SendAsync(request, cancellationToken);
        return new Answer(response.StatusCode, Code: null, ApiVersion: null, await response.Content.ReadAsStringAsync(cancellationToken));
    }

    // Sends a request as raw bytes and waits for the first bytes of the answer, so the server is inside the request.
    private static async Task Send(TcpClient client, string request, string answer)
    {
        await client.GetStream().WriteAsync(System.Text.Encoding.ASCII.GetBytes(request), Ct);
        var buffer = new byte[answer.Length];
        await client.GetStream().ReadExactlyAsync(buffer, Ct);
        Assert.Equal(answer, System.Text.Encoding.ASCII.GetString(buffer));
    }

    private async Task<(DeviceId Id, string Credential)> Device()
    {
        var store = (_app ?? throw new InvalidOperationException("the host isn't started")).Services.GetRequiredService<IPairedDeviceStore>();
        _ = (await store.Mint(RemoteSecrets.Hash("test-code"), RemoteSecrets.CodeLife, "human:cli", Ct)).Value;
        var paired = (await store.Pair(RemoteSecrets.Hash("test-code"), RemoteSecrets.Hash("test-credential-of-this-host"), "phone", Ct)).Value.Device;
        return ((paired ?? throw new InvalidOperationException("the test code didn't pair")).Id, "test-credential-of-this-host");
    }

    private async Task<(bool Enabled, bool Listening)> Status()
    {
        var status = JsonDocument.Parse((await _owner.Ask(CallerRequests.Get("/sindri/remote", CallerRequests.Human(_token.Value)))).Body).RootElement;
        return (status.GetProperty("enabled").GetBoolean(), status.GetProperty("listening").GetBoolean());
    }

    private async Task<string?> OpeningCode()
    {
        var status = JsonDocument.Parse((await _owner.Ask(CallerRequests.Get("/sindri/remote", CallerRequests.Human(_token.Value)))).Body).RootElement;
        return status.TryGetProperty("closedCode", out var code) ? code.GetString() : null;
    }

    // For a loop that looks while the port closes: a connect that waits in the listener's queue at that moment is reset, which says a listener was there, so look again.
    private async Task<bool> StillTakesConnects()
    {
        try
        {
            return await Connects();
        }
        catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionReset)
        {
            return true;
        }
    }

    private async Task<bool> Connects()
    {
        using var client = new TcpClient(AddressFamily.InterNetwork);
        try
        {
            await client.ConnectAsync(IPAddress.Loopback, _port, Ct);
            return true;
        }
        catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionRefused)
        {
            return false;
        }
    }

    private sealed class Hold
    {
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Reached => _reached.Task;

        public Task Wait(CancellationToken cancellationToken)
        {
            _ = _reached.TrySetResult();
            return _released.Task.WaitAsync(cancellationToken);
        }

        public void Release() => _released.SetResult();
    }

    private sealed class HookedListener(RemoteListener inner) : IRemoteListener, IDisposable
    {
        public Func<CancellationToken, Task>? BeforeOpen { get; set; }

        public Func<CancellationToken, Task>? Closing { get; set; }

        public int Port => inner.Port;

        public bool Listening => inner.Listening;

        public string SshTarget => inner.SshTarget;

        public string? ClosedReason => inner.ClosedReason;

        public bool Opening => inner.Opening;

        public void Dispose() => inner.Dispose();

        public async ValueTask<Result<Unit>> Open(CancellationToken cancellationToken)
        {
            await (BeforeOpen?.Invoke(cancellationToken) ?? Task.CompletedTask);
            return await inner.Open(cancellationToken);
        }

        public async ValueTask<Result<Unit>> Close(CancellationToken cancellationToken)
        {
            await (Closing?.Invoke(cancellationToken) ?? Task.CompletedTask);
            return await inner.Close(cancellationToken);
        }
    }
}
