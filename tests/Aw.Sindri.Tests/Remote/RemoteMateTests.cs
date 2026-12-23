using System.Net;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Mate;
using Aw.Sindri.Tests.Callers;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// The Mate for a paired device (issue 5668): it reads the Mate's state and may restart it (the phone asks "are you sure" first), and nobody without a live
/// device credential does either. The Mate's starter, host and forwarder are fakes: nothing here starts an agent.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RemoteMateTests : IAsyncLifetime
{
    private const string State = "/sindri/mate";
    private const string Restart = "/sindri/mate/restart";

    private readonly GatedStarter _starter = new();
    private readonly RemoteHost _host;

    public RemoteMateTests()
    {
        _host = new RemoteHost
        {
            More = services =>
            {
                var sessions = new FakeSessionHost();
                _ = services.AddSingleton<IMateStarter>(_starter)
                    .AddSingleton<ISessionHost>(sessions)
                    .AddSingleton<ISessionPanes>(sessions)
                    .AddSingleton<IMateForwarder>(new FakeMateForwarder(45_001))
                    .AddSingleton<IMateRexHost>(new NoRex());
            },
        };
    }

    public async ValueTask InitializeAsync()
    {
        await _host.InitializeAsync();
        Assert.Equal(HttpStatusCode.OK, (await _host.On()).Status);
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task A_paired_device_reads_the_mate_and_restarts_it()
    {
        var (_, credential) = await _host.Device();

        var before = await _host.Remote.Ask(CallerRequests.Get(State, RemoteHost.Bearer(credential)));
        var restarted = await _host.Remote.Ask(CallerRequests.Post(Restart, "{}", RemoteHost.Bearer(credential)));

        Assert.Equal(HttpStatusCode.OK, before.Status);
        Assert.Contains("\"stopped\"", before.Body, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, restarted.Status);
        Assert.Contains("\"running\"", restarted.Body, StringComparison.Ordinal);
        Assert.Equal(1, _starter.Starts);
    }

    // why: a phone opens the Mate by provider and session; the ports, the tmux socket and the attach command are for this machine
    [Fact]
    public async Task A_paired_device_is_told_which_session_to_open_and_nothing_about_this_machine()
    {
        var (_, credential) = await _host.Device();

        var restarted = await _host.Remote.Ask(CallerRequests.Post(Restart, "{}", RemoteHost.Bearer(credential)));
        var read = await _host.Remote.Ask(CallerRequests.Get(State, RemoteHost.Bearer(credential)));
        var owner = await _host.Owner.Ask(CallerRequests.Get(State, CallerRequests.Human(_host.Token.Value)));

        Assert.All([restarted, read], static answer =>
        {
            using var body = System.Text.Json.JsonDocument.Parse(answer.Body);
            Assert.Equal(["provider", "session", "state"], body.RootElement.EnumerateObject().Select(static p => p.Name).Order(StringComparer.Ordinal), StringComparer.Ordinal);
            Assert.Equal("claude-code", body.RootElement.GetProperty("provider").GetString());
            Assert.Equal(MateSession.Name, body.RootElement.GetProperty("session").GetString());
        });
        Assert.Contains("\"forwarderPort\":45001", owner.Body, StringComparison.Ordinal);
    }

    // why: an agent session on this machine has the launch and caller headers, never a device credential
    [Fact]
    public async Task Without_a_device_credential_the_mate_is_neither_read_nor_restarted()
    {
        (string, string)[] session = [("X-Sindri-Caller", "session"), ("X-Sindri-Token", _host.Token.Value), ("X-Sindri-Launch", "l"), ("X-Sindri-Launch-Secret", "s")];
        (string, string)[][] callers = [[], RemoteHost.Bearer("not-a-credential"), session];

        foreach (var headers in callers)
        {
            var read = await _host.Remote.Ask(CallerRequests.Get(State, headers));
            var restart = await _host.Remote.Ask(CallerRequests.Post(Restart, "{}", headers));

            Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (read.Status, read.Code));
            Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (restart.Status, restart.Code));
        }

        Assert.Equal(0, _starter.Starts);
    }

    [Fact]
    public async Task A_revoked_device_is_refused()
    {
        var (id, credential) = await _host.Device();
        Assert.Equal(HttpStatusCode.OK, (await _host.Revoke(id)).Status);

        var read = await _host.Remote.Ask(CallerRequests.Get(State, RemoteHost.Bearer(credential)));
        var restart = await _host.Remote.Ask(CallerRequests.Post(Restart, "{}", RemoteHost.Bearer(credential)));

        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (read.Status, read.Code));
        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (restart.Status, restart.Code));
        Assert.Equal(0, _starter.Starts);
    }

    [Fact(Timeout = 30_000)]
    public async Task A_revoke_ends_a_restart_that_is_still_running()
    {
        var ct = TestContext.Current.CancellationToken;
        var (id, credential) = await _host.Device();
        _starter.Hold = true;
        var restart = _host.Remote.Ask(CallerRequests.Post(Restart, "{}", RemoteHost.Bearer(credential)));
        await _starter.Entered.Task.WaitAsync(ct);

        Assert.Equal(HttpStatusCode.OK, (await _host.Revoke(id)).Status);

        await _starter.Cancelled.Task.WaitAsync(ct);
        _ = await Assert.ThrowsAnyAsync<HttpRequestException>(() => restart);
    }

    // the watch moves its saved progress when read, and the MCP route opens only for the Mate's own launch
    [Theory]
    [InlineData("/sindri/mate/events")]
    [InlineData("/sindri/mate/mcp")]
    public async Task The_mates_watch_and_mcp_stay_closed(string path)
    {
        var (_, credential) = await _host.Device();

        var answer = await _host.Remote.Ask(CallerRequests.Get(path, RemoteHost.Bearer(credential)));

        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (answer.Status, answer.Code));
    }

    private sealed class GatedStarter : IMateStarter
    {
        private int _starts;

        public int Starts => Volatile.Read(ref _starts);

        public bool Hold { get; set; }

        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask<Result<HostRef>> Start(int forwarderPort, CancellationToken cancellationToken)
        {
            _ = Interlocked.Increment(ref _starts);
            _ = Entered.TrySetResult();
            if (Hold)
            {
                try
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    _ = Cancelled.TrySetResult();
                    throw;
                }
            }

            return new HostRef(HostKind.Tmux, MateSession.Name);
        }
    }

    private sealed class NoRex : IMateRexHost
    {
        public ValueTask<MateRexBlock?> Find(CancellationToken cancellationToken) => ValueTask.FromResult<MateRexBlock?>(null);

        public ValueTask<Result<MateRexBlock?>> Start(string workDir, IReadOnlyList<string> argv, IReadOnlyDictionary<string, string> env, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<MateRexBlock?>>((MateRexBlock?)null);

        public ValueTask Stop(CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }
}
