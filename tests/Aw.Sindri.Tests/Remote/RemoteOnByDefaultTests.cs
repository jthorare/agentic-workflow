using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Host.Remote;
using Aw.Sindri.Tests.Callers;
using Aw.Sindri.Tests.Ledger;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// Remote access is on by default (issue 5561, the owner's 2026-12-18 decision): whenever serve runs, the remote port is open on 127.0.0.1, with no
/// 'sindri remote on'. A person's 'remote off' holds over a restart. With no port named, a taken default port moves remote access to a free one that status names; a port a
/// person named that is taken stays closed, serve runs, and status says why.
/// Each test starts the host with <see cref="RemoteStart"/>, the hosted service 'sindri serve' adds, on a home of its own.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RemoteOnByDefaultTests
{
    private static readonly HumanToken _token = new("token-of-this-start");

    [Fact]
    public void Serve_adds_the_service_that_opens_the_port()
    {
        var services = Host.Registration.SindriHostServiceCollectionExtensions.AddSindriServe(new ServiceCollection());

        Assert.Contains(services, static d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(RemoteStart));
    }

    [Fact]
    public async Task On_a_fresh_home_the_port_is_open_with_no_remote_on_and_an_unpaired_caller_gets_only_the_readiness_answer()
    {
        using var home = new TempHome();
        var port = TestPort.Free();
        await using var app = await Start(home.Path, port);
        using var owner = Owner(app);
        using var remote = new HttpClient { BaseAddress = Local(port), Timeout = TimeSpan.FromSeconds(15) };

        var status = JsonDocument.Parse((await owner.Ask(CallerRequests.Get("/sindri/remote", CallerRequests.Human(_token.Value)))).Body).RootElement;
        var ready = await remote.Ask(CallerRequests.Get("/app/ready"));
        var boards = await remote.Ask(CallerRequests.Get("/sindri/boards"));
        var ownStatus = await remote.Ask(CallerRequests.Get("/sindri/remote", CallerRequests.Human(_token.Value)));

        Assert.Equal((true, true, JsonValueKind.Null), (status.GetProperty("enabled").GetBoolean(), status.GetProperty("listening").GetBoolean(), status.GetProperty("closedReason").ValueKind));
        Assert.Equal(HttpStatusCode.OK, ready.Status);
        Assert.Equal("sindri-remote", JsonDocument.Parse(ready.Body).RootElement.GetProperty("service").GetString());
        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (boards.Status, boards.Code));
        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (ownStatus.Status, ownStatus.Code));   // the human's token is nothing on this port
    }

    [Fact]
    public async Task Remote_off_holds_over_a_restart_and_remote_on_brings_the_port_back()
    {
        using var home = new TempHome();
        var port = TestPort.Free();
        await using (var first = await Start(home.Path, port))
        {
            using var owner = Owner(first);
            Assert.Equal(HttpStatusCode.OK, (await owner.Ask(CallerRequests.Post("/sindri/remote/off", json: null, CallerRequests.Human(_token.Value)))).Status);
            await first.StopAsync(TestContext.Current.CancellationToken);
            var held = first.Services.GetRequiredService<HeldLease>();   // 'sindri stop' releases the lease; this host runs no serve, so the test does
            _ = (await first.Services.GetRequiredService<ILease>().Release(held.Current ?? throw new InvalidOperationException("the host holds no lease"), TestContext.Current.CancellationToken)).Value;
        }

        await using var second = await Start(home.Path, port);
        using var again = Owner(second);
        var off = JsonDocument.Parse((await again.Ask(CallerRequests.Get("/sindri/remote", CallerRequests.Human(_token.Value)))).Body).RootElement;
        Assert.Equal((false, false), (off.GetProperty("enabled").GetBoolean(), off.GetProperty("listening").GetBoolean()));
        Assert.False(Answers(port));

        var on = JsonDocument.Parse((await again.Ask(CallerRequests.Post("/sindri/remote/on", json: null, CallerRequests.Human(_token.Value)))).Body).RootElement;
        Assert.Equal((true, true), (on.GetProperty("enabled").GetBoolean(), on.GetProperty("listening").GetBoolean()));
        Assert.True(Answers(port));
    }

    [Fact]
    public async Task A_port_a_person_named_that_another_program_holds_leaves_serve_running_and_status_says_why()
    {
        using var home = new TempHome();
        using var other = new TcpListener(IPAddress.Loopback, 0);
        other.Start();
        var port = ((IPEndPoint)other.LocalEndpoint).Port;

        await using var app = await Start(home.Path, port);
        using var owner = Owner(app);
        var status = await Status(owner);
        var ping = await owner.Ask(CallerRequests.Get("/sindri/ping", CallerRequests.Human(_token.Value)));

        Assert.Equal(HttpStatusCode.OK, ping.Status);
        Assert.Equal((true, false, port), (status.GetProperty("enabled").GetBoolean(), status.GetProperty("listening").GetBoolean(), status.GetProperty("remotePort").GetInt32()));
        Assert.StartsWith(string.Create(CultureInfo.InvariantCulture, $"another program holds 127.0.0.1:{port}"), status.GetProperty("closedReason").GetString(), StringComparison.Ordinal);
        Assert.False(status.TryGetProperty("closedCode", out _));   // it stays closed, so it is not opening
    }

    [Fact]
    public async Task With_no_port_named_a_taken_default_port_moves_remote_access_to_a_free_port_that_status_names()
    {
        using var home = new TempHome();
        using var other = new TcpListener(IPAddress.Loopback, 0);
        other.Start();
        var taken = ((IPEndPoint)other.LocalEndpoint).Port;

        await using var app = await Start(home.Path, taken, new RemoteListenerOptions(taken, Named: false, PortFile: Path.Combine(home.Path, RemoteListenerOptions.PortFileName)));
        using var owner = Owner(app);
        var status = await Status(owner);
        var port = status.GetProperty("remotePort").GetInt32();
        using var remote = new HttpClient { BaseAddress = Local(port), Timeout = TimeSpan.FromSeconds(15) };

        Assert.NotEqual(taken, port);
        AssertListening(status);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"-L {port}:127.0.0.1:{port} "), status.GetProperty("tunnel").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await remote.Ask(CallerRequests.Get("/app/ready"))).Status);
        Assert.Equal(port, RemoteListenerOptions.Recorded(Path.Combine(home.Path, RemoteListenerOptions.PortFileName), fallback: -1));   // what 'sindri doctor' probes
    }

    [Fact]
    public async Task A_default_port_taken_between_the_look_and_the_bind_moves_to_a_free_port_too()
    {
        using var home = new TempHome();
        using var other = new TcpListener(IPAddress.Loopback, 0);
        other.Start();
        var taken = ((IPEndPoint)other.LocalEndpoint).Port;

        // the look says the port is free; the bind then meets the other program
        var opening = new Stopwatch();
        await using var app = await Start(home.Path, taken, new RemoteListenerOptions(taken, Named: false, Taken: static _ => false), opening);
        opening.Stop();
        using var owner = Owner(app);
        var status = await Status(owner);

        Assert.NotEqual(taken, status.GetProperty("remotePort").GetInt32());
        AssertListening(status);
        // why: the listener waits 6 s for an address to show up (#6234); a refused one must not cost that wait. 5 s leaves room for a loaded machine
        Assert.True(opening.Elapsed < TimeSpan.FromSeconds(5), string.Create(CultureInfo.InvariantCulture, $"the port took {opening.Elapsed.TotalSeconds:0.0} s to open"));
    }

    // A program that was closing, or a child process that still held a copy of a socket of this one, refuses the bind and is gone a moment later (#6572). Kestrel tells nobody.
    [Fact]
    public async Task A_port_that_refuses_the_bind_and_is_free_a_moment_later_opens_all_the_same()
    {
        using var home = new TempHome();
        var port = TestPort.Free();
        using var other = new TcpListener(IPAddress.Loopback, port);
        other.Start();
        using var refused = new AtLogLine("Unable to bind", other.Stop);   // the other program is gone as soon as Kestrel's bind was refused

        await using var app = await Start(home.Path, port, new RemoteListenerOptions(port, Named: true, Taken: static _ => false), logs: refused);
        using var owner = Owner(app);
        var status = await Status(owner);

        Assert.True(refused.Seen, "Kestrel's bind was not refused, so the test staged nothing");
        Assert.Equal(port, status.GetProperty("remotePort").GetInt32());
        AssertListening(status);
        Assert.True(Answers(port));
    }

    // The host the API tests use, plus the service 'sindri serve' adds to open the remote port; it answers once that one attempt is over.
    private static async Task<WebApplication> Start(string home, int port, RemoteListenerOptions? listener = null, Stopwatch? opening = null, ILoggerFactory? logs = null)
    {
        var app = await CallerHost.Start(n => n switch { "AW_SINDRI_HOME" => home, RemotePorts.Variable => port.ToString(CultureInfo.InvariantCulture), _ => null }, _token,
            more: services =>
            {
                _ = services.AddHostedService<RemoteStart>().AddHostedService<BeforeApplicationStarted>();
                _ = logs is null ? services : services.AddSingleton(logs);
                if (listener is not null)
                {
                    // why: the variable above always names a port; a test of "nobody named one" passes the listener its own options
                    _ = services.AddSingleton<IRemoteListener>(sp => new RemoteListener(sp.GetRequiredService<RemoteEndpointSource>(), sp, sp.GetRequiredService<TimeProvider>(), listener));
                }
            });
        opening?.Start();   // from here the host only has the port left to open
        await app.Services.GetServices<IHostedService>().OfType<RemoteStart>().Single().Opened;
        return app;
    }

    // A later lifecycle callback still runs before Kestrel can verify a rebind, even when the default port is taken.
    private sealed class BeforeApplicationStarted(IServiceProvider services) : IHostedLifecycleService
    {
        private Task? _before;
        private RemoteStart? _startService;

        public Task StartingAsync(CancellationToken cancellationToken)
        {
            _startService = services.GetServices<IHostedService>().OfType<RemoteStart>().Single();
            _before = _startService.Opened;
            return Task.CompletedTask;
        }

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StartedAsync(CancellationToken cancellationToken)
        {
            Assert.Same(_before, _startService!.Opened);
            return Task.CompletedTask;
        }

        public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    // The host's only logger: runs an action at the first error line that holds a text.
    private sealed class AtLogLine(string text, Action then) : ILoggerFactory, ILogger
    {
        private int _seen;

        public bool Seen => Volatile.Read(ref _seen) == 1;

        public ILogger CreateLogger(string categoryName) => this;

        public void AddProvider(ILoggerProvider provider)
        {
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel) && formatter(state, exception).Contains(text, StringComparison.Ordinal) && Interlocked.Exchange(ref _seen, 1) == 0)
            {
                then();
            }
        }

        public void Dispose()
        {
        }
    }

    // why: the failure names closedReason, so a red run on a CI machine says why the port stayed closed (#6234)
    private static void AssertListening(JsonElement status)
    {
        var (enabled, listening, reason) = (status.GetProperty("enabled").GetBoolean(), status.GetProperty("listening").GetBoolean(), status.GetProperty("closedReason").GetString());
        Assert.True(enabled && listening && reason is null, $"enabled {enabled}, listening {listening}, closedReason: {reason ?? "none"}");
    }

    private static async Task<JsonElement> Status(HttpClient owner) =>
        JsonDocument.Parse((await owner.Ask(CallerRequests.Get("/sindri/remote", CallerRequests.Human(_token.Value)))).Body).RootElement;

    private static HttpClient Owner(WebApplication app) => new() { BaseAddress = new Uri(app.Urls.First()), Timeout = TimeSpan.FromSeconds(15) };

    private static Uri Local(int port) => new(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}"));

    private static bool Answers(int port)
    {
        try
        {
            using var client = new TcpClient();
            client.Connect(IPAddress.Loopback, port);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
