using System.Security.Cryptography;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The composed launcher (API P10a, U7): stage bounds, SL8, the per-launch files, the host choice.</summary>
[Lane(TestLane.Unit)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class LauncherTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("aw-launcher-").FullName;
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly FakeSessionHost _host = new();
    private readonly FakeTerminalViewer _viewer = new();

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private LauncherOptions Options => new(_home);

    private Launcher Make(Func<bool, ISessionHost>? hostFor = null, ITerminalViewer? viewer = null, params AgentEntry[] entries) =>
        new(new LauncherParts(new AgentCatalog(entries.Length == 0 ? [AgentEntries.ClaudeCode, AgentEntries.Cursor] : entries), hostFor ?? (_ => _host), viewer ?? _viewer, Options, _clock) { ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null) });

    private static StepArgs Step(StepPolicy? policy = null) => new(Model: null, policy, new StepRef("build", "agent"));

    private async Task<T> Drive<T>(ValueTask<T> pending)
    {
        var task = pending.AsTask();
        for (var tick = 0; !task.IsCompleted && tick < 400; tick++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            _clock.Advance(TimeSpan.FromMilliseconds(500));
        }

        return await task.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task An_agent_this_computer_may_not_use_is_never_started_or_resumed(bool attended, bool resumed)
    {
        var launcher = new Launcher(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => _host, _viewer, Options, _clock)
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
            NotUsable = static (agent, _) => ValueTask.FromResult(AgentUse.Refusal(UseKey.Profile("codex").Profile, agent)),
        });
        var asked = A.LaunchRequest().InDirectory(_home);
        var request = (attended ? asked : asked.Unattended(Step())).Build();

        var result = await launcher.Launch(resumed ? request with { Mode = LaunchMode.Resume, Resume = SessionId.From("5b7c1c1e-0000-4000-8000-000000000001") } : request, CancellationToken.None);

        var failed = Assert.IsType<FailedLaunch>(result);
        Assert.Contains("workflow.agent.use", failed.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_host.Started);
    }

    [Fact]
    public async Task Unattended_skips_the_viewer_and_forces_tmux()
    {
        var none = new NoSessionHost();

        var result = await Make(attended => attended ? none : _host).Launch(A.LaunchRequest().InDirectory(_home).Unattended(Step()).Build(), CancellationToken.None);

        Expect.True(result is StartedLaunch { Viewer.Kind: ViewerOutcomeKind.Skipped, Host.Kind: HostKind.Tmux });
        Expect.Equal(0, _viewer.Requests.Count);
        Expect.Equal(1, _host.Started.Count);
    }

    [Fact]
    public async Task Stop_ends_the_session_through_the_end_seam_after_the_host_stopped_it()
    {
        var ended = new List<LaunchId>();
        var launcher = new Launcher(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => _host, _viewer, Options, _clock)
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
            EndLive = (launch, _) =>
            {
                Expect.Equal(0, _host.LiveCount);   // the host stopped it first
                ended.Add(launch);
                return ValueTask.CompletedTask;
            },
        });
        var request = A.LaunchRequest().Build();
        _ = await Drive(launcher.Launch(request, CancellationToken.None));

        _ = await launcher.Stop(request.Launch, CancellationToken.None);

        Expect.Equal(request.Launch, Assert.Single(ended));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StopAll_marks_the_session_interrupted_before_it_stops_it_and_takes_the_mark_back_when_the_stop_fails(bool stopFails)
    {
        var marks = new List<(bool On, int Live)>();
        ISessionHost host = stopFails ? new StopFailsHost(_host) : _host;
        var launcher = new Launcher(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => host, _viewer, Options, _clock)
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
            Interrupting = (_, on) => marks.Add((on, _host.LiveCount)),
        });
        var request = A.LaunchRequest().Build();
        _ = await Drive(launcher.Launch(request, CancellationToken.None));

        var ended = await launcher.StopAll([request.Launch], CancellationToken.None);

        Assert.Equal(stopFails ? 0 : 1, ended);
        (bool, int)[] expected = stopFails ? [(true, 1), (false, 1)] : [(true, 1)];
        Assert.Equal(expected, marks);
    }

    [Fact]
    public async Task A_continue_is_refused_when_the_host_cant_say_whether_the_session_is_gone()
    {
        var origin = NodeRunAddress.Of(WorkflowRunId.From("triage@1:1"), NodeId.From("bugfix"));

        var refusal = await Make().Refusal(origin.Launch(), origin, CancellationToken.None);

        Assert.Contains("can't say", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_host_stop_records_no_end_and_leaves_the_session_to_its_heartbeat()
    {
        var ended = 0;
        var host = new StopFailsHost(_host);
        var launcher = new Launcher(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => host, _viewer, Options, _clock)
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
            EndLive = (_, _) =>
            {
                ended++;
                return ValueTask.CompletedTask;
            },
        });
        var request = A.LaunchRequest().Build();
        _ = await Drive(launcher.Launch(request, CancellationToken.None));

        var stopped = await launcher.Stop(request.Launch, CancellationToken.None);

        Assert.True(stopped.IsError);   // tmux could not end it: the agent is still running
        Expect.Equal(0, ended);   // so the row stays live and the files stay
    }

    private sealed class StopFailsHost(FakeSessionHost inner) : ISessionHost
    {
        public HostKind Kind => inner.Kind;

        public ValueTask<Kernel.Result<HostRef>> Start(HostSession session, TimeSpan timeout, CancellationToken cancellationToken) => inner.Start(session, timeout, cancellationToken);

        public ValueTask<Kernel.Result<Kernel.Unit>> Stop(HostRef host, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Kernel.Result<Kernel.Unit>>(Kernel.KernelErrors.Unavailable.With("tmux did not answer"));

        public ValueTask<bool> Exists(HostRef host, CancellationToken cancellationToken) => inner.Exists(host, cancellationToken);

        public ValueTask<int> AttachedClients(HostRef host, CancellationToken cancellationToken) => inner.AttachedClients(host, cancellationToken);

        public IReadOnlyList<string> AttachArgv(HostRef host) => inner.AttachArgv(host);

        public ValueTask<HostFacts> Probe(CancellationToken cancellationToken) => inner.Probe(cancellationToken);
    }

    [Fact]
    public async Task Host_past_4s_is_Failed_009_stage_host_and_kills_the_session()
    {
        var overran = new OverranHost();

        var result = await Make(_ => overran).Launch(A.LaunchRequest().Build(), CancellationToken.None);

        Expect.True(result is FailedLaunch { Stage: LaunchStage.Host } failed && failed.Error.Code == SindriErrors.LaunchTimedOut.Code);
        Expect.Equal(0, overran.LiveCount);
    }

    [Fact]
    public async Task Viewer_hang_is_Started_with_viewer_failed_009()
    {
        var result = await Drive(Make(viewer: new HangingViewer()).Launch(A.LaunchRequest().Build(), CancellationToken.None));

        Expect.True(result is StartedLaunch { Viewer: { Kind: ViewerOutcomeKind.Failed, Code: var code } } && string.Equals(code, "SND-LAUNCH-009", StringComparison.Ordinal));
        Expect.Equal(1, _host.LiveCount);
    }

    [Fact]
    public async Task None_host_viewer_failure_is_launch_failed()
    {
        _viewer.Script(ViewerOutcome.Failed(SindriErrors.LaunchViewerFailed.Code, "boom"));

        var result = await Make(_ => new NoSessionHost()).Launch(A.LaunchRequest().Build(), CancellationToken.None);

        Expect.True(result is FailedLaunch { Stage: LaunchStage.Host } failed && failed.Error.Code == SindriErrors.LaunchViewerFailed.Code);
        Expect.True(_viewer.Requests.Single().AttachArgv.Contains("claude", StringComparer.Ordinal));   // the viewer runs the agent itself on a none host
    }

    [Fact]
    public async Task The_secret_is_in_a_0600_file_beside_its_hash_and_never_in_what_the_host_is_given()
    {
        var launcher = Make();
        var request = A.LaunchRequest().Build();

        var started = (StartedLaunch)await launcher.Launch(request, CancellationToken.None);

        var session = _host.Started.Single();
        var hashFile = Path.Combine(Options.SecretsDirectory, request.Launch.Value + ".hash");
        var secretFile = Path.Combine(Options.SecretsDirectory, request.Launch.Value + ".secret");
        var secret = (await File.ReadAllTextAsync(secretFile, TestContext.Current.CancellationToken)).Trim();
        Expect.Equal("sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret))), (await File.ReadAllTextAsync(hashFile, TestContext.Current.CancellationToken)).Trim());
        Expect.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(secretFile));
        Expect.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(hashFile));
        Expect.Equal(secretFile, session.Env["AW_SINDRI_LAUNCH_SECRET_FILE"]);
        Expect.True(!session.Env.ContainsKey("AW_SINDRI_LAUNCH_SECRET"));
        Expect.Equal("1", session.Env["AW_SINDRI_CHILD"]);
        Expect.Equal(request.Launch.Value, session.Env["AW_SINDRI_LAUNCH"]);
        Expect.True(!session.Argv.Any(a => a.Contains(secret, StringComparison.Ordinal)) && !session.Env.Values.Any(v => v.Contains(secret, StringComparison.Ordinal)));
        Expect.True(!started.ToString().Contains(secret, StringComparison.Ordinal));

        _ = await launcher.Stop(request.Launch, CancellationToken.None);

        Expect.True(!File.Exists(hashFile) && !File.Exists(secretFile));
    }

    [Fact]
    public async Task A_relaunch_of_a_live_launch_after_a_restart_answers_it_and_leaves_the_session_and_its_hash_alone()
    {
        var request = A.LaunchRequest().Build();
        var first = (StartedLaunch)await Make().Launch(request, CancellationToken.None);
        var hashFile = LaunchSecrets.PathFor(Options.SecretsDirectory, request.Launch);
        var hash = await File.ReadAllTextAsync(hashFile, TestContext.Current.CancellationToken);

        var again = await Make().Launch(request, CancellationToken.None);   // a new process: nothing in memory remembers the first

        Expect.True(again is StartedLaunch started && started.Host == first.Host);
        Expect.Equal(1, _host.LiveCount);   // never stopped
        Expect.Equal(1, _host.Started.Count);   // never started twice
        Expect.Equal(hash, await File.ReadAllTextAsync(hashFile, TestContext.Current.CancellationToken));   // the live wrap's secret still proves its heartbeats
    }

    [Fact]
    public async Task A_resume_runs_the_resume_template_with_the_session_it_was_given()
    {
        var id = Core.Ids.SessionId.From("0b1f6c3e-52d4-4c7a-9a58-3d1e7f9a2b10");
        var request = A.LaunchRequest().Resuming(id).Build();

        _ = await Make().Launch(request, CancellationToken.None);

        var argv = _host.Started.Single().Argv;
        Expect.Sequence(["claude", "--resume", id.Value], [.. argv.SkipWhile(a => a != "--").Skip(1).Take(3)]);
    }

    [Fact]
    public async Task A_Step_on_an_added_entry_with_no_argvHash_is_Failed_012()
    {
        var result = await Make(hostFor: null, viewer: null, AgentEntries.Aider).Launch(A.LaunchRequest().InDirectory(_home).WithAgent(AgentId.From("aider")).Unattended(Step()).Build(), CancellationToken.None);

        Expect.True(result is FailedLaunch failed && failed.Error.Code == SindriErrors.LaunchNotApproved.Code);
        Expect.Equal(0, _host.LiveCount);
    }

    [Fact]
    public async Task A_Step_policy_file_is_written_0600_passed_as_settings_and_deleted_on_stop()
    {
        var launcher = Make();
        var request = A.LaunchRequest().InDirectory(_home).Unattended(Step(new StepPolicy(["Read"], StepPermissionMode.ReadOnly, WritablePath: null))).Build();

        _ = await launcher.Launch(request, CancellationToken.None);

        var argv = _host.Started.Single().Argv;
        var path = argv[argv.ToList().IndexOf("--settings") + 1];
        Expect.True(File.Exists(path));
        Expect.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));

        _ = await launcher.Stop(request.Launch, CancellationToken.None);

        Expect.True(!File.Exists(path));
        Expect.True(new LaunchFileStore(Options).ReportsTurnEnds(request.Launch));   // an ended session can still be offered to wait for (issue 6030)
        Expect.True(!new LaunchFileStore(Options).Launches().Contains(request.Launch));   // and its id is not an open one: the note alone never lets a caller in
    }

    [Fact]
    public async Task A_Claude_Step_policy_file_denies_the_holdout_store_under_the_Sindri_home()
    {
        var options = new LauncherOptions(_home) { SindriHome = "/sindri/home" };
        var launcher = new Launcher(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => _host, _viewer, options, _clock) { ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null) });
        var request = A.LaunchRequest().InDirectory(_home).Unattended(Step(new StepPolicy(["Read"], StepPermissionMode.ReadOnly, WritablePath: null))).Build();

        _ = await launcher.Launch(request, CancellationToken.None);

        var argv = _host.Started.Single().Argv;
        var text = await File.ReadAllTextAsync(argv[argv.ToList().IndexOf("--settings") + 1], TestContext.Current.CancellationToken);
        Expect.True(text.Contains("Read(//sindri/home/holdout/**)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_Step_brief_is_appended_to_the_seed()
    {
        var request = A.LaunchRequest().InDirectory(_home).Unattended(Step() with { Brief = "Report with: sindri workflow complete X." }).Build();

        _ = await Make().Launch(request, CancellationToken.None);

        Expect.True(_host.Started.Single().Argv.Any(static a => a.EndsWith("This is the build step, block agent. Report with: sindri workflow complete X.", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_Step_without_a_brief_keeps_the_plain_seed()
    {
        var request = A.LaunchRequest().InDirectory(_home).Unattended(Step()).Build();

        _ = await Make().Launch(request, CancellationToken.None);

        Expect.True(_host.Started.Single().Argv.Any(static a => a.EndsWith("This is the build step, block agent.", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_graph_node_launch_omits_the_sindri_item_seed_and_keeps_the_step_seed()
    {
        var node = NodeRunAddress.Of(WorkflowRunId.From("stage-todo-design@6:1"), NodeId.From("design_scoped"));
        var request = A.LaunchRequest().InDirectory(_home).Unattended(Step() with { Brief = "/system-design (the text in $AW_SINDRI_RUN_DIR/brief.json)" }).Build() with { Node = node };

        _ = await Make().Launch(request, CancellationToken.None);

        var argv = _host.Started.Single().Argv;
        Expect.True(argv.Contains("This is the build step, block agent. /system-design (the text in $AW_SINDRI_RUN_DIR/brief.json)", StringComparer.Ordinal));
        Expect.True(!argv.Any(static a => a.Contains("sindri_item", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_Step_policy_an_entry_cannot_express_is_Failed_013_and_starts_nothing()
    {
        var noPolicy = AgentEntries.Aider with { Source = CatalogSource.Builtin };   // a built-in needs no approved argv hash, so the launch reaches the form check
        var request = A.LaunchRequest().InDirectory(_home).WithAgent(noPolicy.Id).Unattended(Step(new StepPolicy(["Read"], StepPermissionMode.Plan, WritablePath: null))).Build();

        var result = await Make(hostFor: null, viewer: null, AgentEntries.ClaudeCode, noPolicy).Launch(request, CancellationToken.None);

        Expect.Equal(SindriErrors.LaunchFormUnsupported.Code, Assert.IsType<FailedLaunch>(result).Error.Code);
        Expect.Equal(0, _host.LiveCount);
    }

    [Fact]
    public async Task An_unknown_agent_is_Failed_003()
    {
        var result = await Make().Launch(A.LaunchRequest().WithAgent(AgentId.From("ghost")).Build(), CancellationToken.None);

        Expect.True(result is FailedLaunch failed && failed.Error.Code == SindriErrors.LaunchAgentMissing.Code);
    }

    [Fact]
    public async Task Probe_reports_the_terminal_the_host_and_one_row_per_catalog_entry()
    {
        var probed = await Make(hostFor: null, viewer: null, AgentEntries.ClaudeCode, AgentEntries.Aider).Probe(CancellationToken.None);

        Expect.Equal("exec-template", probed.Terminal.Kind);
        Expect.Equal(HostKind.Tmux, probed.Host.Kind);
        Assert.Equal(["claude-code", "aider"], probed.Targets.Select(t => t.Id.Value), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_pre_chosen_session_id_is_carried_on_the_started_launch()
    {
        var result = await Make().Launch(A.LaunchRequest().Build(), CancellationToken.None);

        var started = Assert.IsType<StartedLaunch>(result);
        Assert.Matches("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$", started.ChosenSession);
        Assert.Contains(started.ChosenSession, _host.Started.Single().Argv, StringComparer.Ordinal);   // the id the agent was told is the id recorded
    }

    [Fact]
    public async Task A_reported_session_id_is_not_known_at_start()
    {
        var result = await Make(hostFor: null, viewer: null, AgentEntries.Codex).Launch(A.LaunchRequest().WithAgent(AgentId.From("codex")).Build(), CancellationToken.None);

        Assert.Null(Assert.IsType<StartedLaunch>(result).ChosenSession);
    }

    [Fact]
    public async Task A_reported_entry_gets_a_0600_capture_rule_that_stop_deletes()
    {
        var codex = AgentEntries.Codex with { IdCapture = "rollout-(.*)\\.jsonl$", ReportedNewestFile = "~/.codex/sessions/*/*/*/rollout-*.jsonl" };
        var launcher = Make(hostFor: null, viewer: null, codex);
        var request = A.LaunchRequest().WithAgent(codex.Id).Build();

        _ = await launcher.Launch(request, CancellationToken.None);

        var file = Path.Combine(Options.LaunchesDirectory, LaunchFiles.CaptureName(request.Launch));
        var rule = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken)).RootElement;
        Expect.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
        Expect.Equal((codex.SessionIdPattern, codex.ReportedNewestFile, codex.IdCapture), (rule.GetProperty("sessionIdPattern").GetString(), rule.GetProperty("newestFile").GetString(), rule.GetProperty("capture").GetString()));
        Expect.True(!(await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken)).Contains((await File.ReadAllTextAsync(Options.SecretsDirectory + "/" + request.Launch.Value + ".secret", TestContext.Current.CancellationToken)).Trim(), StringComparison.Ordinal));

        _ = await launcher.Stop(request.Launch, CancellationToken.None);

        Expect.True(!File.Exists(file));
    }

    [Fact]
    public async Task A_pre_chosen_entry_gets_no_capture_rule()
    {
        var request = A.LaunchRequest().Build();

        _ = await Make().Launch(request, CancellationToken.None);

        Expect.True(!File.Exists(Path.Combine(Options.LaunchesDirectory, LaunchFiles.CaptureName(request.Launch))));
    }
}
