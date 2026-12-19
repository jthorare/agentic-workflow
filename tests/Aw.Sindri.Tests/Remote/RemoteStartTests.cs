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
    private readonly int _port = FreePort();
    private WebApplication? _app;
    private HttpClient _owner = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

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

        for (var look = 0; look < 150 && await Connects(); look++)
        {
            await Task.Delay(100, Ct);
        }

        Assert.False(await Connects());
    }

    // The host the API tests use, with the service 'sindri serve' adds and the real listener behind the hooks.
    private async Task<RemoteStart> Host(Func<CancellationToken, Task>? opening = null)
    {
        _app = await CallerHost.Start(n => n switch { "AW_SINDRI_HOME" => _home.Path, RemotePorts.Variable => _port.ToString(CultureInfo.InvariantCulture), _ => null }, _token,
            more: services => _ = services.AddHostedService<RemoteStart>().AddSingleton<IRemoteListener>(sp => Listener =
                new HookedListener(new RemoteListener(sp.GetRequiredService<RemoteEndpointSource>(), sp, sp.GetRequiredService<TimeProvider>(), new RemoteListenerOptions(_port, Named: true))) { Opening = opening }));
        _owner = new HttpClient { BaseAddress = new Uri(_app.Urls.First()), Timeout = TimeSpan.FromSeconds(30) };
        return _app.Services.GetServices<IHostedService>().OfType<RemoteStart>().Single();
    }

    private async Task<Answer> Turn(string way, CancellationToken cancellationToken)
    {
        using var request = CallerRequests.Post("/sindri/remote/" + way, json: null, CallerRequests.Human(_token.Value));
        using var response = await _owner.SendAsync(request, cancellationToken);
        return new Answer(response.StatusCode, Code: null, ApiVersion: null, await response.Content.ReadAsStringAsync(cancellationToken));
    }

    private async Task<(bool Enabled, bool Listening)> Status()
    {
        var status = JsonDocument.Parse((await _owner.Ask(CallerRequests.Get("/sindri/remote", CallerRequests.Human(_token.Value)))).Body).RootElement;
        return (status.GetProperty("enabled").GetBoolean(), status.GetProperty("listening").GetBoolean());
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

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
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
        public Func<CancellationToken, Task>? Opening { get; init; }

        public Func<CancellationToken, Task>? Closing { get; set; }

        public int Port => inner.Port;

        public bool Listening => inner.Listening;

        public string SshTarget => inner.SshTarget;

        public string? ClosedReason => inner.ClosedReason;

        public void Dispose() => inner.Dispose();

        public async ValueTask<Result<Unit>> Open(CancellationToken cancellationToken)
        {
            await (Opening?.Invoke(cancellationToken) ?? Task.CompletedTask);
            return await inner.Open(cancellationToken);
        }

        public async ValueTask<Result<Unit>> Close(CancellationToken cancellationToken)
        {
            await (Closing?.Invoke(cancellationToken) ?? Task.CompletedTask);
            return await inner.Close(cancellationToken);
        }
    }
}
