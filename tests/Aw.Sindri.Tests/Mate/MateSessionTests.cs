using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Mate;

namespace Aw.Sindri.Tests.Mate;

/// <summary>
/// The Centralized Mate's session (Boards PR 8): what it is started with (a clean environment, no shell or file tools, one MCP server that names the forwarder and holds no secret),
/// that a restart replaces the old session and its secret, and that the status reads the session without starting it.
/// </summary>
public sealed class MateSessionTests : IDisposable
{
    private static readonly AgentEntry _claude = new(AgentId.From("claude-code"), Label: "Claude Code", Bin: "claude", ProcessName: "claude", Transcripts: null, Resume: null) { PolicyForm = PolicyForm.ClaudeSettingsFile };
    private readonly string _home = Directory.CreateTempSubdirectory("aw-mate-").FullName;
    private readonly FakeSessionHost _host = new() { AnswersPresence = true };
    private readonly FakeEnvironment _environment = new();
    private readonly InMemoryMateRecordStore _records = new();
    private readonly MateLaunchRegistry _launch;

    public MateSessionTests()
    {
        _launch = new MateLaunchRegistry(new LauncherOptions(_home));
    }

    private MateCredentials Current() => _launch.Current ?? throw new InvalidOperationException("no Mate launch is open");

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private MateStarter Starter() => new(new MateFolder(new FakeSindriHome(_home)), _launch, new FixedAgentCatalog(_claude), _environment, _host);

    private RestartMateService Restart(IMateForwarder forwarder) =>
        MateServices.Restart(new MateSeat(_host, _host), forwarder, Starter(), _records);

    private GetMateService Read(IMateForwarder forwarder, MateSeat? seat = null) =>
        new(seat ?? new MateSeat(_host, _host), forwarder, new FixedCallerContextAccessor(A.Caller().Session().Build()), _records);

    [Fact, Trait("Lane", "unit")]
    public async Task The_mate_starts_with_a_clean_truecolor_environment_orchestrator_mcp_and_a_folder_that_is_no_repo()
    {
        _environment.Set("HOME", "/Users/x");
        _environment.Set("TERM", "dumb");
        _environment.Set("GH_TOKEN", "ghs_secret");
        _environment.Set("AW_SINDRI_TOKEN", "human-token");

        var started = await Starter().Start(4242, resume: null, choice: null, TestContext.Current.CancellationToken);

        Assert.False(started.IsError);
        var session = Assert.Single(_host.Started);
        Assert.Equal("snd-mate", session.Name);
        Assert.True(session.CleanEnvironment);
        Assert.Null(session.RepoPath);
        Assert.Equal(Path.Combine(_home, "mate"), session.WorkDir);
        Assert.Equal("/Users/x", session.Env["HOME"]);
        Assert.Equal("tmux-256color", session.Env["TERM"]);
        Assert.Equal("truecolor", session.Env["COLORTERM"]);
        Assert.False(session.Env.ContainsKey("AW_SINDRI_ONEOFF"));
        Assert.False(session.Env.ContainsKey("GH_TOKEN"));
        Assert.False(session.Env.ContainsKey("AW_SINDRI_TOKEN"));
        var argv = session.Argv.ToList();
        Assert.Contains("--strict-mcp-config", argv, StringComparer.Ordinal);
        Assert.DoesNotContain("--tools", argv, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_old_start_report_is_gone_before_the_mate_starts_with_the_hook()
    {
        var report = Path.Combine(_home, "mate", "started");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        await File.WriteAllTextAsync(report, "", TestContext.Current.CancellationToken);
        var thereAtStart = true;
        _host.Starting = _ => thereAtStart = File.Exists(report);

        _ = await Starter().Start(4242, resume: null, choice: null, TestContext.Current.CancellationToken);

        Assert.False(thereAtStart);
        Assert.Contains("--settings", Assert.Single(_host.Started).Argv, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_start_that_cannot_note_its_report_fails()
    {
        _ = Directory.CreateDirectory(Path.Combine(_home, "mate", "start-hook"));   // nothing can be written over it

        var started = await Starter().Start(4242, resume: null, choice: null, TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.MateStartFailed.Code, started.Error.Code);
        Assert.DoesNotContain(_home, started.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_host.Started);
        Assert.Null(_launch.Current);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_start_refused_because_the_session_exists_keeps_the_report_of_the_mate_before() =>
        Assert.True(await ReportIsThereAfter(KernelErrors.Conflict.With("made up")));

    [Fact, Trait("Lane", "unit")]
    public async Task A_start_that_timed_out_leaves_the_report_deleted() =>
        Assert.False(await ReportIsThereAfter(SindriErrors.LaunchTimedOut.With("made up")));

    private async Task<bool> ReportIsThereAfter(Error refused)
    {
        _ = Directory.CreateDirectory(Path.Combine(_home, "mate"));
        await File.WriteAllTextAsync(Path.Combine(_home, "mate", "start-hook"), "", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_home, "mate", "started"), "", TestContext.Current.CancellationToken);
        _host.FailNextStart(refused);

        var started = await Starter().Start(4242, resume: null, choice: null, TestContext.Current.CancellationToken);

        Assert.True(started.IsError);
        return File.Exists(Path.Combine(_home, "mate", "started"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_mate_gets_the_owners_text_after_sindris_own()
    {
        var store = new FakeStandingInstructions();
        _ = await store.Write(board: null, "Answer in one line.", TestContext.Current.CancellationToken);
        var starter = new MateStarter(new MateFolder(new FakeSindriHome(_home)), _launch, new FixedAgentCatalog(_claude), _environment, _host, owner: new MateOwnerChoices(profile: null, store));
        _ = await starter.Start(4242, resume: null, choice: null, TestContext.Current.CancellationToken);
        var told = Assert.Single(Assert.Single(_host.Started).Argv, a => a.Contains("Orchestrator Mate", StringComparison.Ordinal));
        Assert.EndsWith("Answer in one line.\n", told, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task When_rex_is_available_the_mate_runs_natively_in_rex_with_truecolor_and_exposes_its_rex_block()
    {
        var ct = TestContext.Current.CancellationToken;
        var rex = new FakeMateRexHost();
        var forwarder = new FakeMateForwarder(port: 4242);
        var starter = new MateStarter(new MateFolder(new FakeSindriHome(_home)), _launch, new FixedAgentCatalog(_claude), _environment, _host, rex);
        var seat = new MateSeat(_host, _host, rex);
        var restart = MateServices.Restart(seat, forwarder, starter, _records);

        var started = await restart.Handle(new RestartMateRequest(), ct);

        Assert.False(started.IsError);
        Assert.Equal("running", started.Value.State);
        Assert.Equal("rex", started.Value.Socket);
        Assert.Equal("block:01a2951f-49fe-79e7-84b0-b9300f3a87e0", started.Value.RexBlock);
        Assert.Empty(_host.Started);
        Assert.Equal("xterm-256color", rex.LastEnv?["TERM"]);
        Assert.Equal("truecolor", rex.LastEnv?["COLORTERM"]);

        var status = await Read(forwarder, seat).Handle(new GetMateRequest(), ct);
        Assert.Equal("rex", status.Value.Socket);
        Assert.Equal("block:01a2951f-49fe-79e7-84b0-b9300f3a87e0", status.Value.RexBlock);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_start_only_starts_a_mate_that_is_stopped()
    {
        var ct = TestContext.Current.CancellationToken;
        var restart = Restart(new FakeMateForwarder(port: 4242));

        var first = await restart.Handle(new RestartMateRequest(OnlyIfStopped: true), ct);
        var again = await restart.Handle(new RestartMateRequest(OnlyIfStopped: true), ct);

        Assert.Equal("running", first.Value.State);
        Assert.Equal("running", again.Value.State);
        _ = Assert.Single(_host.Started);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_mcp_config_names_the_forwarder_and_holds_no_secret()
    {
        _ = await Starter().Start(4242, resume: null, choice: null, TestContext.Current.CancellationToken);

        var config = await File.ReadAllTextAsync(Path.Combine(_home, "mate", "mcp.json"), TestContext.Current.CancellationToken);
        var secret = Current().Secret.Value;

        Assert.Contains("http://127.0.0.1:4242/sindri/mate/mcp", config, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, config, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, string.Join(' ', _host.Started[0].Argv) + string.Join(' ', _host.Started[0].Env.Values), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_failed_start_forgets_the_launch_so_no_secret_stays_open()
    {
        _host.FailNextStart(SindriErrors.LaunchTimedOut.With("tmux is down"));

        var started = await Starter().Start(4242, resume: null, choice: null, TestContext.Current.CancellationToken);

        Assert.Equal("SND-MATE-002", started.Error.Code);
        Assert.Null(_launch.Current);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_restart_replaces_the_session_and_the_old_secret_stops_being_current()
    {
        var ct = TestContext.Current.CancellationToken;
        var service = Restart(new FakeMateForwarder(port: 4242));
        _ = await service.Handle(new RestartMateRequest(), ct);
        var first = Current();

        var again = await service.Handle(new RestartMateRequest(), ct);

        Assert.False(again.IsError);
        Assert.Equal("running", again.Value.State);
        Assert.Equal(4242, again.Value.ForwarderPort);
        Assert.Equal(2, _host.Started.Count);
        Assert.False(_launch.IsCurrent(first.Launch));
        Assert.True(_launch.IsCurrent(Current().Launch));
    }

    [Fact(Timeout = 30_000), Trait("Lane", "unit")]
    public async Task Overlapping_restarts_run_one_after_the_other_and_the_surviving_session_keeps_its_secret()
    {
        var ct = TestContext.Current.CancellationToken;
        var forwarder = new GatedForwarder(4242);
        var service = Restart(forwarder);

        var first = service.Handle(new RestartMateRequest(), ct).AsTask();
        await forwarder.Entered.Task.WaitAsync(ct);
        var second = service.Handle(new RestartMateRequest(), ct).AsTask();
        await Task.Delay(150, ct);   // the second one is where it would mint over the first's secret
        forwarder.Release.SetResult();
        var answers = await Task.WhenAll(first, second);

        Assert.Equal(1, forwarder.MostAtOnce);   // the second restart did not start until the first had finished
        Assert.All(answers, a => Assert.False(a.IsError));
        Assert.Equal(2, _host.Started.Count);
        Assert.Equal(1, _host.LiveCount);
        Assert.True(_launch.IsCurrent(Current().Launch));
        Assert.NotNull(_launch.Current);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_forwarder_that_cannot_listen_stops_the_restart_before_any_session_starts()
    {
        var answer = await Restart(new FakeMateForwarder(port: null)).Handle(new RestartMateRequest(), TestContext.Current.CancellationToken);

        Assert.Equal("SND-MATE-003", answer.Error.Code);
        Assert.Empty(_host.Started);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_status_reads_the_session_and_starts_nothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var read = Read(new FakeMateForwarder(port: 4242));

        var before = await read.Handle(new GetMateRequest(), ct);
        _ = await Restart(new FakeMateForwarder(port: 4242)).Handle(new RestartMateRequest(), ct);
        var after = await read.Handle(new GetMateRequest(), ct);

        Assert.Equal(("stopped", null), (before.Value.State, before.Value.Attach));
        Assert.Equal("running", after.Value.State);
        Assert.NotNull(after.Value.Attach);
        _ = Assert.Single(_host.Started);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_left_from_before_the_control_plane_restarted_reads_stale_not_running()
    {
        var ct = TestContext.Current.CancellationToken;
        _ = await Restart(new FakeMateForwarder(port: 4242)).Handle(new RestartMateRequest(), ct);
        var afterRestart = Read(new FakeMateForwarder(port: null));

        var status = await afterRestart.Handle(new GetMateRequest(), ct);

        Assert.Equal("stale", status.Value.State);
        Assert.Null(status.Value.ForwarderPort);
        Assert.NotNull(status.Value.Attach);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_mate_whose_agent_ended_reads_stopped_and_its_last_output_stays_reachable()
    {
        var ct = TestContext.Current.CancellationToken;
        var forwarder = new FakeMateForwarder(port: 4242);
        _ = await Restart(forwarder).Handle(new RestartMateRequest(), ct);
        _host.End("snd-mate");   // the agent exited; remain-on-exit keeps the tmux session and its dead pane

        var status = await Read(forwarder).Handle(new GetMateRequest(), ct);

        Assert.Equal("stopped", status.Value.State);
        Assert.NotNull(status.Value.Attach);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_start_that_may_not_replace_starts_a_mate_whose_agent_ended()
    {
        var ct = TestContext.Current.CancellationToken;
        var forwarder = new FakeMateForwarder(port: 4242);
        _ = await Restart(forwarder).Handle(new RestartMateRequest(), ct);
        _host.End("snd-mate");

        var started = await Restart(forwarder).Handle(new RestartMateRequest(OnlyIfStopped: true), ct);

        Assert.Equal("running", started.Value.State);
        Assert.Equal(2, _host.Started.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_mate_whose_pane_cannot_be_asked_keeps_reading_running()
    {
        var ct = TestContext.Current.CancellationToken;
        var forwarder = new FakeMateForwarder(port: 4242);
        _ = await Restart(forwarder).Handle(new RestartMateRequest(), ct);
        _host.PaneLookupFails = true;   // tmux did not answer: nothing says the agent ended

        var status = await Read(forwarder).Handle(new GetMateRequest(), ct);

        Assert.Equal("running", status.Value.State);
    }

    private sealed class GatedForwarder(int port) : IMateForwarder
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int MostAtOnce { get; private set; }

        public LaunchId? Launch => A.FirstLaunchId;

        public int? Port => port;

        public async ValueTask<Result<int>> EnsureStarted(CancellationToken cancellationToken)
        {
            var now = Interlocked.Increment(ref _inside);
            MostAtOnce = Math.Max(MostAtOnce, now);
            _ = Entered.TrySetResult();
            try
            {
                await Release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                return port;
            }
            finally
            {
                _ = Interlocked.Decrement(ref _inside);
            }
        }

        private int _inside;
    }

    internal sealed class NeverStops : ICommandGate
    {
        public ValueTask<IDisposable?> Enter(CancellationToken cancellationToken) => ValueTask.FromResult<IDisposable?>(null);
    }
}
