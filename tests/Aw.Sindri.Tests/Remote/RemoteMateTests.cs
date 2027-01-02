using System.Net;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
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

    private readonly GatedStarter _starter;
    private readonly FakeSessionHost _sessions = new() { AnswersPresence = true };
    private readonly InMemoryMateRecordStore _records = new();
    private readonly RemoteHost _host;

    public RemoteMateTests()
    {
        _starter = new GatedStarter(_sessions);
        _host = new RemoteHost
        {
            More = services => _ = services.AddSingleton<IMateStarter>(_starter)
                .AddSingleton<ISessionHost>(_sessions)
                .AddSingleton<ISessionPanes>(_sessions)
                .AddSingleton<IMateForwarder>(new FakeMateForwarder(45_001))
                .AddSingleton<IMateRexHost>(new NoRex())
                .AddSingleton<IMateRecordStore>(_records),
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

    // why: a phone opens the Mate by its session and reads its provider/model/note; the ports, tmux socket, Rex block and attach command stay host-only
    [Fact]
    public async Task A_paired_device_is_told_the_session_to_open_and_nothing_about_this_machine()
    {
        var (_, credential) = await _host.Device();

        var restarted = await _host.Remote.Ask(CallerRequests.Post(Restart, "{}", RemoteHost.Bearer(credential)));
        var read = await _host.Remote.Ask(CallerRequests.Get(State, RemoteHost.Bearer(credential)));
        var owner = await _host.Owner.Ask(CallerRequests.Get(State, CallerRequests.Human(_host.Token.Value)));

        Assert.All([restarted, read], static answer =>
        {
            using var body = System.Text.Json.JsonDocument.Parse(answer.Body);
            var told = body.RootElement.EnumerateObject().Where(static p => p.Value.ValueKind != System.Text.Json.JsonValueKind.Null);
            Assert.Equal(["session", "state"], told.Select(static p => p.Name).Order(StringComparer.Ordinal), StringComparer.Ordinal);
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

    // the old Mate is stopped by now: a dropped phone must not leave the owner with none
    [Fact(Timeout = 30_000)]
    public async Task A_revoke_after_the_old_mate_stopped_leaves_the_new_one_starting()
    {
        var ct = TestContext.Current.CancellationToken;
        var (id, credential) = await _host.Device();
        _starter.Hold = true;
        var restart = _host.Remote.Ask(CallerRequests.Post(Restart, "{}", RemoteHost.Bearer(credential)));
        await _starter.Entered.Task.WaitAsync(ct);

        Assert.Equal(HttpStatusCode.OK, (await _host.Revoke(id)).Status);

        _ = await Assert.ThrowsAnyAsync<HttpRequestException>(() => restart);
        _starter.Release.SetResult();
        await _starter.Completed.Task.WaitAsync(ct);
        Assert.False(_starter.Cancelled.Task.IsCompleted);
    }

    [Fact]
    public async Task A_failed_restart_tells_a_device_nothing_about_the_computer()
    {
        const string Reason = "Access to the path '/home/someone/sindri-app/mate' is denied.";
        var (_, credential) = await _host.Device();
        _starter.Fails = Reason;

        var phone = await _host.Remote.Ask(CallerRequests.Post(Restart, "{}", RemoteHost.Bearer(credential)));
        var owner = await _host.Owner.Ask(CallerRequests.Post(Restart, "{}", CallerRequests.Human(_host.Token.Value)));

        Assert.Equal(owner.Code, phone.Code);
        Assert.DoesNotContain("sindri-app", phone.Body, StringComparison.Ordinal);
        Assert.Contains("look at the computer", phone.Body, StringComparison.Ordinal);
        Assert.Contains("sindri-app", owner.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_restart_from_a_device_is_recorded_under_that_device()
    {
        var (id, credential) = await _host.Device();

        _ = await _host.Remote.Ask(CallerRequests.Post(Restart, "{}", RemoteHost.Bearer(credential)));
        var rows = await _host.Owner.Ask(CallerRequests.Get("/sindri/ledger?type=command.handled&max=200", CallerRequests.Human(_host.Token.Value)));

        Assert.Contains("RestartMate", rows.Body, StringComparison.Ordinal);
        Assert.Contains("remote:" + id.Value, rows.Body, StringComparison.Ordinal);
    }

    // issue 5668: a restart takes seconds, and a phone can ask for one at any time
    [Fact(Timeout = 30_000)]
    public async Task Another_command_gets_through_while_a_restart_is_running()
    {
        var ct = TestContext.Current.CancellationToken;
        var (_, credential) = await _host.Device();
        _starter.Hold = true;
        var restart = _host.Remote.Ask(CallerRequests.Post(Restart, "{}", RemoteHost.Bearer(credential)));
        await _starter.Entered.Task.WaitAsync(ct);

        var other = await _host.Owner.Ask(CallerRequests.Post("/sindri/remote/pair-codes", json: null, CallerRequests.Human(_host.Token.Value)));

        Assert.True(other.Status == HttpStatusCode.OK, other.Status + " " + other.Body);
        _starter.Release.SetResult();
        Assert.Equal(HttpStatusCode.OK, (await restart).Status);
    }

    // issue 5668: the phone's "Start" may rest on an old reading; a start must never stop a Mate that runs
    [Fact]
    public async Task A_start_leaves_a_running_mate_alone()
    {
        var ct = TestContext.Current.CancellationToken;
        var (_, credential) = await _host.Device();
        var mate = new HostSession(MateSession.Name, "/tmp", ["agent"], new Dictionary<string, string>(StringComparer.Ordinal));
        var running = (await _sessions.Start(mate, TimeSpan.FromSeconds(1), ct)).Value;
        _records.Record = new MateRecord(Wanted: true) { ForwarderPort = 45_001, Launch = Testing.A.FirstLaunchId };

        var start = await _host.Remote.Ask(CallerRequests.Post(Restart + "?onlyIfStopped=true", "{}", RemoteHost.Bearer(credential)));

        Assert.Equal(HttpStatusCode.OK, start.Status);
        Assert.Contains("\"running\"", start.Body, StringComparison.Ordinal);
        Assert.Equal(0, _starter.Starts);
        Assert.True(await _sessions.Exists(running, ct));
    }

    // a paired device receives Provider, Model, and Note while host-local ForwarderPort, Socket, Attach, and RexBlock stay stripped
    [Fact]
    public async Task A_device_sees_provider_model_and_note_while_host_paths_stay_stripped()
    {
        const string Note = "This is a new conversation: the last one ran on codex";
        var ct = TestContext.Current.CancellationToken;
        var (_, credential) = await _host.Device();
        var mate = new HostSession(MateSession.Name, "/tmp", ["agent"], new Dictionary<string, string>(StringComparer.Ordinal));
        _ = await _sessions.Start(mate, TimeSpan.FromSeconds(1), ct);
        _records.Record = new MateRecord(Wanted: true, Agent: AgentId.From("claude-code"), Note: Note)
        {
            Model = "opus",
            ForwarderPort = 45_001,
            Launch = Testing.A.FirstLaunchId,
        };

        var phone = await _host.Remote.Ask(CallerRequests.Get(State, RemoteHost.Bearer(credential)));
        var owner = await _host.Owner.Ask(CallerRequests.Get(State, CallerRequests.Human(_host.Token.Value)));

        using var phoneJson = System.Text.Json.JsonDocument.Parse(phone.Body);
        Assert.Equal((Note, "claude-code", "opus"), (
            phoneJson.RootElement.GetProperty("note").GetString(),
            phoneJson.RootElement.GetProperty("provider").GetString(),
            phoneJson.RootElement.GetProperty("model").GetString()));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, phoneJson.RootElement.GetProperty("forwarderPort").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, phoneJson.RootElement.GetProperty("socket").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, phoneJson.RootElement.GetProperty("attach").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, phoneJson.RootElement.GetProperty("rexBlock").ValueKind);
        Assert.Contains(Note, owner.Body, StringComparison.Ordinal);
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

    private sealed class GatedStarter(FakeSessionHost sessions) : IMateStarter
    {
        private int _starts;

        public int Starts => Volatile.Read(ref _starts);

        public bool Hold { get; set; }

        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string? Fails { get; set; }

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask<Result<MateRecord>> Start(int forwarderPort, MateRecord? resume, MateChoice? choice, CancellationToken cancellationToken)
        {
            _ = Interlocked.Increment(ref _starts);
            _ = Entered.TrySetResult();
            if (Hold)
            {
                try
                {
                    await Release.Task.WaitAsync(cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    _ = Cancelled.TrySetResult();
                    throw;
                }
            }

            _ = Completed.TrySetResult();
            if (Fails is { } reason)
            {
                return SindriErrors.MateStartFailed.With(reason);
            }

            var session = new HostSession(MateSession.Name, "/tmp", ["agent"], new Dictionary<string, string>(StringComparer.Ordinal));
            var started = await sessions.Start(session, TimeSpan.FromSeconds(1), cancellationToken);
            return started.IsError ? started.Error : new MateRecord(Wanted: true);
        }
    }

    private sealed class NoRex : IMateRexHost
    {
        public ValueTask<MateRexBlock?> Find(CancellationToken cancellationToken) => ValueTask.FromResult<MateRexBlock?>(null);

        public ValueTask<bool?> Presence(CancellationToken cancellationToken) => ValueTask.FromResult<bool?>(false);

        public ValueTask<Result<MateRexBlock?>> Start(string workDir, IReadOnlyList<string> argv, IReadOnlyDictionary<string, string> env, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<MateRexBlock?>>((MateRexBlock?)null);

        public ValueTask Stop(CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }
}
