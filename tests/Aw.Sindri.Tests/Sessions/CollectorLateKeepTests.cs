using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Sessions;
using Aw.Sindri.Features.SweepLostSessions;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing.Launch;
using static Aw.Sindri.Tests.Sessions.SessionData;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>
/// A source that is late or fails takes nothing away from what the same process had before (#6542); a source that answers does, at once. Scope 'own' and no TMUX in the
/// agent's environment, as for a stand-in under /bin/bash on macOS: the tmux socket is all that lists the session. Time is the harness's fake clock.
/// </summary>
public sealed class CollectorLateKeepTests : IDisposable
{
    private const string Own = "/home/sindri/tmux";
    private const string Socket = Own + "/tmux-501/default";
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(1);
    private static readonly SessionSettings _ownScope = SessionSettings.Defaults with { Scope = SessionScope.Own, OwnTmuxDirectory = Own };

    private readonly LateSources _sources = new();

    public void Dispose() => _sources.Dispose();

    private CollectorHarness Collector(SessionSettings? settings = null) =>
        new(
            settings ?? _ownScope,
            _sources,
            records: _sources,
            fleet: _sources,
            hosts: new SessionHosts(_sources, _sources, _sources, new FakeTeamNames(), new FakeTerminalNames(), new FakeLaunchFiles()));

    private static TmuxServerView View(int panePid = 405) => new([new TmuxPane(panePid, "wall-a", 0, 0, "%0")], []);

    private void Server(int pid = 400, long ticks = 90)
    {
        _ = _sources.Table.With(Proc(pid, 1, "tmux: server", ticks: ticks), files: ["socket:[7]"]);
        _sources.Sockets[7] = Socket;
        _ = _sources.Tmux.With(Socket, View());
    }

    private void Agent(string name = "claude", long ticks = 100, int parent = 405, string cwd = "/w/api", IReadOnlyList<string>? files = null, params (string, string)[] environment)
    {
        _ = _sources.Table.With(Proc(405, 400, "bash", ticks: 95));
        _ = _sources.Table.With(Proc(410, parent, name, argv0: name, ticks: ticks), SessionHostData.Env(environment), cwd, files);
    }

    private async Task LatePass(CollectorHarness c, string source, int? pid = null, int skip = 0)
    {
        var before = _sources.Stuck.Count;
        _sources.Stick(source, pid, skip);
        var pass = c.Pass(_budget);
        await _sources.Stuck.Reached(before + 1);
        c.Base.Clock.Advance(_budget);
        _ = await pass;
        _sources.Release();
        await c.Discovery.AbandonedSettled();
    }

    private static ObservedSession Listed(CollectorHarness c) => Assert.Single(c.Snapshot.Current!.Sessions);

    private static (string?, string?, string?) Place(ObservedSession session) => (session.Host.Tmux?.Socket, session.Host.Tmux?.Session, session.Host.Tmux?.Pane);

    private static void NothingEnded(CollectorHarness c)
    {
        Assert.DoesNotContain(c.Memory.Pending, static change => change.Kind == FleetChangeKind.Gone);
        Assert.Empty(c.Snapshot.Current!.RecentlyEnded);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("tmux", null)]
    [InlineData("cwd", 410)]
    public async Task A_late_source_leaves_the_process_its_pane_and_directory(string source, int? pid)
    {
        var c = Collector();
        Server();
        Agent();
        _ = await c.Pass(_budget);
        Assert.Equal((Socket, "wall-a", "%0"), Place(Listed(c)));

        for (var pass = 0; pass < 5; pass++)
        {
            await LatePass(c, source, pid);

            var kept = Listed(c);
            Assert.Equal((Socket, "wall-a", "%0"), Place(kept));
            Assert.Equal("/w/api", kept.Cwd);
            var row = Assert.Single(c.Snapshot.Current!.Problems);
            Assert.Equal((source, "SND-SESSION-001"), (row.Source, row.Code));
        }

        NothingEnded(c);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_new_agent_gets_its_pane_in_the_first_pass_after_a_late_tmux()
    {
        var c = Collector();
        Server();
        Agent();
        _ = await c.Pass(_budget);

        _ = _sources.Table.With(Proc(505, 400, "bash", ticks: 195));
        _ = _sources.Table.With(Proc(510, 505, "claude", argv0: "claude", ticks: 200), SessionHostData.Env(), "/w/new");
        _ = _sources.Tmux.With(Socket, new TmuxServerView([new TmuxPane(405, "wall-a", 0, 0, "%0"), new TmuxPane(505, "wall-b", 0, 0, "%1")], []));
        await LatePass(c, "tmux");

        var locator = new SnapshotTerminalPaneLocator(c.Snapshot, new TmuxHostOptions());
        Assert.Equal((Socket, null, null), Place(NewAgent(c)));
        Assert.Equal(SindriErrors.AgentPaneUnknown.Code, (await locator.Find(NewAgent(c).Ref, TestContext.Current.CancellationToken)).Error.Code);

        _ = await c.After(TimeSpan.FromSeconds(2));

        Assert.Equal((Socket, "wall-b", "%1"), Place(NewAgent(c)));
        Assert.Equal("%1", (await locator.Find(NewAgent(c).Ref, TestContext.Current.CancellationToken)).Value.Pane);
    }

    private static ObservedSession NewAgent(CollectorHarness c) => Assert.Single(c.Snapshot.Current!.Sessions, static s => string.Equals(s.Cwd, "/w/new", StringComparison.Ordinal));

    [Fact, Trait("Lane", "unit")]
    public async Task A_tmux_server_that_does_not_answer_leaves_the_pane()
    {
        var c = Collector();
        Server();
        Agent();
        _ = await c.Pass(_budget);

        _sources.Tmux.Fail(Socket);
        _ = await c.After(TimeSpan.FromSeconds(2));

        Assert.Equal((Socket, "wall-a", "%0"), Place(Listed(c)));
        NothingEnded(c);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_pane_that_tmux_says_is_gone_goes_at_once_and_stays_gone()
    {
        var c = Collector();
        Server();
        Agent();
        _ = await c.Pass(_budget);

        _ = _sources.Tmux.With(Socket, new TmuxServerView([], []));
        _ = await c.After(TimeSpan.FromSeconds(2));
        Assert.Equal((Socket, null, null), Place(Listed(c)));

        await LatePass(c, "tmux");

        Assert.Equal((Socket, null, null), Place(Listed(c)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_process_whose_tmux_server_is_gone_keeps_no_pane()
    {
        var c = Collector(SessionSettings.Defaults);
        Server();
        Agent();
        _ = await c.Pass(_budget);

        _sources.Table.Exit(400);
        Agent(parent: 1);
        await LatePass(c, "cwd", 410);

        Assert.Null(Listed(c).Host.Tmux);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_restarted_tmux_server_with_the_same_pane_id_gives_no_kept_pane()
    {
        var c = Collector(SessionSettings.Defaults);
        Server();
        Agent();
        _ = await c.Pass(_budget);

        Server(ticks: 200);   // another process: the same socket, and its own %0
        await LatePass(c, "tmux");

        Assert.Equal((Socket, null, null), Place(Listed(c)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_reused_pid_inherits_no_pane()
    {
        var c = Collector();
        Server();
        Agent();
        _ = await c.Pass(_budget);

        Agent(ticks: 200);
        await LatePass(c, "tmux");

        Assert.Equal((Socket, null, null), Place(Listed(c)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_reused_pid_inherits_no_directory()
    {
        var c = Collector();
        Server();
        Agent();
        _ = await c.Pass(_budget);

        Agent(ticks: 200, cwd: "/w/other");
        await LatePass(c, "cwd", 410);

        Assert.Null(Listed(c).Cwd);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("open-files", "codex")]
    [InlineData("fleet-states", "claude")]
    [InlineData("claude-records", "claude")]
    public async Task A_late_source_of_the_session_id_ends_no_session(string source, string name)
    {
        var c = Collector();
        Server();
        const string Id = "aaaaaaaa-0000-4000-8000-000000000010";
        Agent(name, files: name == "codex" ? ["/h/.codex/sessions/rollout-" + Id + ".jsonl"] : null);
        if (source == "fleet-states")
        {
            _ = _sources.Fleet.With(Hook(HookState.Running, c.Now) with { Session = SessionId.From(Id), AgentPid = 410, AgentStartTicks = 100 });
        }
        else if (source == "claude-records")
        {
            _ = _sources.Records.With(new ClaudeRecord(410, "100") { Session = SessionId.From(Id), Kind = "interactive", Cwd = "/w/api", Status = "busy", StatusUpdatedAt = c.Now });
        }

        _ = await c.Pass(_budget);
        Assert.Equal(SessionId.From(Id), Listed(c).Ref.Id);

        await LatePass(c, source, source == "open-files" ? 410 : null);

        Assert.Equal(SessionId.From(Id), Listed(c).Ref.Id);
        NothingEnded(c);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_empty_answer_about_a_process_does_not_replace_a_kept_one()
    {
        var c = Collector();
        Server();
        const string Id = "aaaaaaaa-0000-4000-8000-000000000010";
        Agent("codex", files: ["/h/.codex/sessions/rollout-" + Id + ".jsonl"], environment: ("AW_META_LANE", "lane-a"));
        _ = await c.Pass(_budget);

        _sources.Blind = true;
        _ = await c.After(TimeSpan.FromSeconds(2));

        var kept = Listed(c);
        Assert.Equal((SessionId.From(Id), "/w/api", "lane-a"), (kept.Ref.Id, kept.Cwd, kept.Lane));
        NothingEnded(c);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("claude-records", true)]
    [InlineData("claude-records", false)]
    [InlineData("fleet-states", true)]
    [InlineData("fleet-states", false)]
    public async Task An_idle_state_that_was_not_read_again_never_nudges_or_ends_the_session(string source, bool late)
    {
        var c = Collector();
        Server();
        const string Id = "aaaaaaaa-0000-4000-8000-000000000011";
        const string Launch = "LCH-0123456789abcdef0123456789abcdef";
        Agent(environment: ("AW_SINDRI_LAUNCH", Launch));
        var fromRecord = string.Equals(source, "claude-records", StringComparison.Ordinal);
        _ = _sources.Records.With(new ClaudeRecord(410, "100") { Session = SessionId.From(Id), Kind = "interactive", Cwd = "/w/api", Status = fromRecord ? "idle" : null, StatusUpdatedAt = c.Now });
        if (!fromRecord)
        {
            _ = _sources.Fleet.With(new FleetStateFile(AgentId.From("claude-code"), SessionId.From(Id), HookState.Idle, c.Now));
        }

        _ = await c.Pass(_budget);
        var stalledAfter = TimeSpan.FromMinutes(30);
        Assert.Equal(IdleAction.Nudge, Sweep(c, Launch, stalledAfter, nudged: false, after: stalledAfter));

        // the session works from here on, and the one source that would say so stays away
        c.Base.Clock.Advance(stalledAfter + stalledAfter);
        if (late)
        {
            await LatePass(c, source);
        }
        else
        {
            _sources.Broken = source;
            _ = await c.Pass(_budget);
        }

        Assert.Equal(
            (IdleAction.None, IdleAction.None),
            (Sweep(c, Launch, stalledAfter, nudged: false, after: TimeSpan.Zero), Sweep(c, Launch, stalledAfter, nudged: true, after: TimeSpan.Zero)));

        _sources.Broken = null;
        _ = await c.After(TimeSpan.FromSeconds(2));
        Assert.Equal(
            (IdleAction.Nudge, IdleAction.End),
            (Sweep(c, Launch, stalledAfter, nudged: false, after: TimeSpan.Zero), Sweep(c, Launch, stalledAfter, nudged: true, after: TimeSpan.Zero)));
    }

    // what the idle sweep decides from this snapshot, with no turn marker: only the collector's idle-since can start its clock
    private static IdleAction Sweep(CollectorHarness c, string launch, TimeSpan stalledAfter, bool nudged, TimeSpan after)
    {
        var files = new FakeLaunchFiles();
        var id = LaunchId.From(launch);
        if (nudged)
        {
            files.MarkNudged(id, c.Now - stalledAfter);
        }

        var inputs = new IdleReads(files, c.Snapshot).Read(id, c.Now);
        return IdleRules.Decide(inputs with { Now = c.Now + after }, stalledAfter);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_environment_read_that_runs_late_keeps_the_lane()
    {
        var c = Collector();
        Server();
        Agent(environment: ("AW_META_LANE", "lane-a"));
        _ = await c.Pass(_budget);

        await LatePass(c, "environment", 410, skip: 1);   // the first read says it is no judge child

        Assert.Equal("lane-a", Listed(c).Lane);
        NothingEnded(c);
    }
}
