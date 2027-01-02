using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Features.Launching;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Launching;

/// <summary>The launcher service (UI spec E-1, E-6; API P10a U9): which requests it acts on, when it claims, the takeover wait, and the one outcome.</summary>
[Lane(TestLane.Unit)]
public sealed partial class LauncherServiceTests
{
    private static readonly LaunchId _a = LaunchId.From("LCH-" + new string('0', 31) + "1");
    private static readonly LaunchId _b = LaunchId.From("LCH-" + new string('0', 31) + "2");
    private static readonly LaunchId _c = LaunchId.From("LCH-" + new string('0', 31) + "3");
    private static readonly TimeSpan _beyondDeadline = TimeSpan.FromSeconds(61);

    private readonly LauncherRig _rig = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<PendingLaunch> Filed(LaunchId launch, LaunchMode mode = LaunchMode.Open)
    {
        await _rig.Request(launch, mode);
        return Assert.Single(await _rig.Tick(), p => p.Request.Launch == launch);
    }

    private async Task Boot()
    {
        await _rig.Boot();
        await _rig.Item();
        _ = await _rig.Tick();   // the start-up sweep, over a ledger with nothing in flight
    }

    [Fact]
    public async Task Acts_only_on_fresh_requests_with_no_outcome()
    {
        await Boot();
        using var caller = _rig.Caller();
        await _rig.Request(_a);   // never ticked, so it is older than the queue's limit when the service first sees it
        _rig.Slice.Clock.Advance(LaunchRules.QueueLimit + TimeSpan.FromSeconds(1));
        await _rig.Request(_b);
        await _rig.Request(_c);
        await _rig.Append(EventTypes.LaunchFailed, new LaunchFailed(_c, A.FirstItemId, "SND-LAUNCH-003", "gone"), "launch.outcome:" + _c.Value, A.FirstItemId);

        var due = await _rig.Tick();

        Expect.Equal(_b, Assert.Single(due).Request.Launch);   // the fresh one only
        Expect.Equal(SindriErrors.LaunchInterrupted.Code, Assert.Single(_rig.Failures, f => f.Launch == _a).Code);   // the stale one is swept
        Assert.DoesNotContain(_rig.Failures, f => f.Launch == _b);
        Assert.Empty(_rig.Launcher.Requests);
        Assert.True(await _rig.Launch(due[0]));
        Expect.Equal(_b, Assert.Single(_rig.Launcher.Requests).Launch);   // not the one that has an outcome, not the stale one
    }

    // why: a card's Start and Resume show the terminal themselves; the launch is attended all the same
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_request_reaches_the_launcher_attended_and_with_its_own_word_on_the_window(bool noViewer)
    {
        await Boot();
        using var caller = _rig.Caller();
        await _rig.Append(EventTypes.ItemOpenRequested, new ItemOpenRequested(_a, A.FirstItemId, LaunchMode.Open, AgentId.From("claude-code"), "default") { NoViewer = noViewer }, "item.open-requested:" + _a.Value, A.FirstItemId);

        Assert.True(await _rig.Launch(Assert.Single(await _rig.Tick())));

        var asked = Assert.Single(_rig.Launcher.Requests);
        Expect.Equal((true, noViewer), (asked.Attended, asked.NoViewer));
    }

    [Fact]
    public async Task Claims_only_with_the_reserve_left()
    {
        await Boot();
        using var caller = _rig.Caller();
        var pending = await Filed(_a);
        _rig.Slice.Clock.Advance(TimeSpan.FromSeconds(31));   // 29 s of the deadline remain, and one launch may take 30 s

        var launched = await _rig.Launch(pending);

        Assert.False(launched);
        Assert.Empty(_rig.Launcher.Requests);
        _rig.Slice.Clock.Advance(_beyondDeadline - TimeSpan.FromSeconds(31));
        _ = await _rig.Tick();
        Expect.Equal(SindriErrors.LaunchInterrupted.Code, Assert.Single(_rig.Failures).Code);   // the sweep fails it instead
    }

    [Fact]
    public async Task Expiry_racing_a_start_leaves_one_outcome_started()
    {
        _rig.Timings = _rig.Timings with { LaunchLimit = TimeSpan.FromMinutes(5) };   // so the limit does not fire before the expiry does
        await Boot();
        using var caller = _rig.Caller();
        var pending = await Filed(_a);
        var gate = new TaskCompletionSource();
        _rig.Launcher.Hold = gate.Task;
        var running = _rig.Launch(pending);
        await LauncherRig.Until(() => _rig.Launcher.Requests.Count == 1);

        _rig.Slice.Clock.Advance(_beyondDeadline);
        _ = await _rig.Tick();   // the expiry runs while Launch is still running: the request is claimed, so it skips it
        gate.SetResult();
        var launched = await running;

        Assert.True(launched);
        Assert.Empty(_rig.Failures);
        _ = Assert.Single(_rig.Recorded(EventTypes.LaunchStarted));
    }

    [Fact]
    public async Task Crash_lost_claim_is_swept_as_007()
    {
        await _rig.Boot();
        await _rig.Item();
        using var caller = _rig.Caller();
        await _rig.Request(_a);   // claimed by a process that died before it recorded an outcome

        var due = await _rig.Tick();   // the new process's first tick

        Assert.Empty(due);
        Expect.Equal(SindriErrors.LaunchInterrupted.Code, Assert.Single(_rig.Failures).Code);
        Assert.Empty(_rig.Launcher.Requests);
    }

    [Fact]
    public async Task Never_retries()
    {
        await Boot();
        using var caller = _rig.Caller();
        var pending = await Filed(_a);
        _rig.Launcher.FailNextWith(SindriErrors.LaunchAgentMissing.With("gone"));

        Assert.False(await _rig.Launch(pending));
        _rig.Slice.Clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Empty(await _rig.Tick());
        Assert.Empty(await _rig.Tick());
        _rig.Restart();
        Assert.Empty(await _rig.Tick());   // nor after a restart: the failure is the outcome

        _ = Assert.Single(_rig.Launcher.Requests);
        Expect.Equal(SindriErrors.LaunchAgentMissing.Code, Assert.Single(_rig.Failures).Code);
    }





    [Fact]
    public async Task Late_attach_poll_appends_viewer_attached_once_after_restart()
    {
        await Boot();
        using var caller = _rig.Caller();
        _rig.Launcher.Viewer = ViewerOutcome.Unconfirmed;
        var pending = await Filed(_a);
        Assert.True(await _rig.Launch(pending));
        var session = new HostRef(HostKind.Tmux, "snd-" + _a.Value);
        _ = await _rig.Host.Start(new HostSession(session.Name, "/work/demo", ["claude"], new Dictionary<string, string>(StringComparer.Ordinal)), TimeSpan.FromSeconds(1), Token);
        _rig.Restart();   // the control plane restarts while the viewer is unconfirmed

        _ = await _rig.Tick();
        Assert.Empty(_rig.Recorded(EventTypes.LaunchViewerAttached));   // no client yet
        _rig.Host.AttachClient(session);
        _ = await _rig.Tick();
        _ = await _rig.Tick();

        var attached = Assert.Single(_rig.Recorded(EventTypes.LaunchViewerAttached));
        Expect.Equal(_a, _rig.Payload<LaunchViewerAttached>(attached).Launch);
    }

    // why: a claimed launch whose limit ends after the deadline could be joined by a second start
    [Fact]
    public void The_limits_of_a_launch_fit_inside_its_deadline()
    {
        var timings = LaunchTimings.For(TimeProvider.System);

        Assert.Equal((TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30)), (timings.Deadline, timings.LaunchLimit, timings.ClaimReserve));
        Assert.True(timings.ClaimReserve >= timings.LaunchLimit);
        Assert.Equal(TimeSpan.FromSeconds(120), timings.CheckoutLimit);
        var longest = timings.QueueLimit + (timings.Deadline - timings.ClaimReserve) + timings.LaunchLimit + timings.CheckoutLimit + timings.LaunchLimit;
        Assert.True(LaunchRules.SettledWithin >= longest + LaunchRules.StopGrace);
        Assert.True(LaunchRules.SettledWithin < LaunchRules.StalledAfter);   // why: a stalled request is asked for again, so one that only waits must not count as stalled
        var host = new LauncherOptions("/home/demo").HostDeadline;
        Assert.Equal(TimeSpan.FromSeconds(15), host);
        Assert.True(host < timings.LaunchLimit);
    }

    // a checkout of a large repo on a busy computer takes most of ten seconds before the agent's host even starts
    [Fact]
    public async Task A_launch_that_takes_twelve_seconds_starts()
    {
        await Boot();
        using var caller = _rig.Caller();
        var pending = await Filed(_a);
        var slow = new TaskCompletionSource();
        _rig.Launcher.Hold = slow.Task;
        var running = _rig.Launch(pending);
        await LauncherRig.Until(() => _rig.Launcher.Requests.Count == 1);

        _rig.Slice.Clock.Advance(TimeSpan.FromSeconds(12));
        _ = slow.TrySetResult();

        Assert.True(await running);
        Assert.Empty(_rig.Failures);
    }

    [Fact]
    public async Task A_launch_over_its_limit_is_009()
    {
        await Boot();
        using var caller = _rig.Caller();
        var pending = await Filed(_a);
        _rig.Launcher.Hold = new TaskCompletionSource().Task;   // never answers
        var running = _rig.Launch(pending);
        await LauncherRig.Until(() => _rig.Launcher.Requests.Count == 1);

        _rig.Slice.Clock.Advance(TimeSpan.FromSeconds(31));

        Assert.False(await running);
        var failure = Assert.Single(_rig.Failures);
        Expect.Equal((SindriErrors.LaunchTimedOut.Code, LaunchStage.Backstop), (failure.Code, failure.Stage));   // a window may have opened: the copy needs to tell this from a host-stage -009
        Assert.Contains(_a, _rig.Launcher.Stops);   // a launch that finished late must leave no session
    }

    [Fact]
    public async Task Attach_opens_the_viewer_on_the_live_session_and_starts_no_process()
    {
        await Boot();
        using var caller = _rig.Caller();
        Assert.True(await _rig.Launch(await Filed(_a)));
        var attach = await Filed(_b, LaunchMode.Attach);

        Assert.True(await _rig.Launch(attach));

        _ = Assert.Single(_rig.Launcher.Requests);   // only the first launch started a process
        var viewing = Assert.Single(_rig.Viewer.Requests);
        Expect.Equal("snd-" + _a.Value, viewing.Host.Name);
        var started = _rig.Recorded(EventTypes.LaunchStarted).Select(_rig.Payload<LaunchStarted>).Single(s => s.Launch == _b);
        Expect.Equal(LaunchMode.Attach, started.Mode);
    }

    [Fact]
    public async Task Attach_with_no_live_session_is_the_launchers_006()
    {
        await Boot();
        using var caller = _rig.Caller();
        _rig.Launcher.FailNextWith(SindriErrors.LaunchNoSession.With("no session"));

        Assert.False(await _rig.Launch(await Filed(_a, LaunchMode.Attach)));

        Expect.Equal(SindriErrors.LaunchNoSession.Code, Assert.Single(_rig.Failures).Code);
        Assert.Empty(_rig.Viewer.Requests);
        Assert.Empty(_rig.Launcher.Requests);   // the answer is known from the view: the launcher is not asked, so it can't hang the request
    }

    [Fact]
    public async Task A_resume_while_the_agents_session_runs_fails_006_and_starts_nothing()
    {
        await Boot();
        using var caller = _rig.Caller();
        _rig.Launcher.PreChosenSession = SessionId.From("0198f2a1-0000-7000-8000-000000000001");
        Assert.True(await _rig.Launch(await Filed(_a)));   // live, with a session id
        Assert.True(await _rig.Launch(await Filed(_b, LaunchMode.Attach)));   // the attach row carries the same id

        Assert.False(await _rig.Launch(await Filed(_c, LaunchMode.Resume)));

        Expect.Equal(SindriErrors.LaunchNoSession.Code, Assert.Single(_rig.Failures).Code);
        _ = Assert.Single(_rig.Launcher.Requests);   // only the first open started a process
    }

    [Fact]
    public async Task Attach_is_held_to_the_claim_reserve_like_a_start()
    {
        await Boot();
        using var caller = _rig.Caller();
        Assert.True(await _rig.Launch(await Filed(_a)));
        var attach = await Filed(_b, LaunchMode.Attach);
        _rig.Slice.Clock.Advance(TimeSpan.FromSeconds(31));   // 29 s of the deadline remain, and one launch may take 30 s

        Assert.False(await _rig.Launch(attach));

        Assert.Empty(_rig.Viewer.Requests);   // unclaimed, the sweep fails it instead of a window opening late
    }

    [Fact]
    public async Task An_unconfirmed_attach_viewer_is_watched_and_turns_opened_when_a_client_attaches()
    {
        await Boot();
        using var caller = _rig.Caller();
        Assert.True(await _rig.Launch(await Filed(_a)));
        var session = new HostRef(HostKind.Tmux, "snd-" + _a.Value);
        _ = await _rig.Host.Start(new HostSession(session.Name, "/work/demo", ["claude"], new Dictionary<string, string>(StringComparer.Ordinal)), TimeSpan.FromSeconds(1), Token);
        _rig.Viewer.Script(ViewerOutcome.Unconfirmed);
        Assert.True(await _rig.Launch(await Filed(_b, LaunchMode.Attach)));

        _rig.Host.AttachClient(session);
        _ = await _rig.Tick();

        Expect.Equal(_b, Assert.Single(_rig.Recorded(EventTypes.LaunchViewerAttached).Select(_rig.Payload<LaunchViewerAttached>)).Launch);
    }

    [Fact]
    public async Task A_restart_adopts_the_live_sessions_and_one_whose_wrap_died_ends_as_lost()
    {
        await Boot();
        using var caller = _rig.Caller();
        Assert.True(await _rig.Launch(await Filed(_a)));
        _rig.Restart();   // Sindri restarts: nothing remembers a heartbeat

        _ = await _rig.Tick();

        Expect.Equal(_a, Assert.Single(_rig.Liveness.Active()));
        Assert.Empty(_rig.Liveness.Silent(_rig.Slice.Clock.GetUtcNow() + TimeSpan.FromSeconds(119), LaunchRules.LostAfter));
        Expect.Equal(_a, Assert.Single(_rig.Liveness.Silent(_rig.Slice.Clock.GetUtcNow() + LaunchRules.LostAfter, LaunchRules.LostAfter)));   // no beat ever comes: it ends as lost
    }

    [Fact]
    public async Task Recover_ends_a_gone_session_at_once()
    {
        await Boot();
        using var caller = _rig.Caller();
        Assert.True(await _rig.Launch(await Filed(_a)));
        _rig.Host.AnswersPresence = true;   // tmux can be asked, and it has no session of this launch: the agent ended while Sindri was down
        _rig.Restart();

        _ = await _rig.Tick();

        Expect.Equal(_a, Assert.Single(_rig.Liveness.Silent(_rig.Slice.Clock.GetUtcNow(), LaunchRules.LostAfter)));   // issue 6025: lost at the next sweep, not 120 s later
    }

    [Fact]
    public async Task Recover_adopts_a_live_session_with_the_full_time_to_its_first_heartbeat()
    {
        await Boot();
        using var caller = _rig.Caller();
        Assert.True(await _rig.Launch(await Filed(_a)));
        _ = await _rig.Host.Start(new HostSession(LaunchSessionName.For(_a), "/work/demo", ["claude"], new Dictionary<string, string>(StringComparer.Ordinal)), TimeSpan.FromSeconds(1), Token);
        _rig.Host.AnswersPresence = true;
        _rig.Restart();

        _ = await _rig.Tick();

        Expect.Equal(_a, Assert.Single(_rig.Liveness.Active()));
        Assert.Empty(_rig.Liveness.Silent(_rig.Slice.Clock.GetUtcNow() + TimeSpan.FromSeconds(119), LaunchRules.LostAfter));
    }

    [Fact]
    public async Task Recover_does_not_end_a_session_that_another_host_started()
    {
        await Boot();
        using var caller = _rig.Caller();
        Assert.True(await _rig.Launch(await Filed(_a)));
        _rig.Host.AnswersPresence = true;   // this host has no session of that name
        _rig.Host.Socket = "sindri-launch-other";   // and the row's attach command is not this host's own: the session was started on another socket
        _rig.Restart();

        _ = await _rig.Tick();

        Expect.Equal(_a, Assert.Single(_rig.Liveness.Active()));
        Assert.Empty(_rig.Liveness.Silent(_rig.Slice.Clock.GetUtcNow() + TimeSpan.FromSeconds(119), LaunchRules.LostAfter));   // "not here" proves nothing about a session of another host
    }

    [Fact]
    public async Task A_request_swept_after_a_crash_has_its_session_stopped()
    {
        await _rig.Boot();
        await _rig.Item();
        using var caller = _rig.Caller();
        await _rig.Request(_a);   // the process died after the host started the session and before the outcome was written

        _ = await _rig.Tick();

        Expect.Equal(SindriErrors.LaunchInterrupted.Code, Assert.Single(_rig.Failures).Code);
        Assert.Contains(_a, _rig.Launcher.Stops);   // not left running invisibly under a failed row
    }

    [Fact]
    public async Task A_shutdown_in_the_middle_of_a_launch_stops_the_session_it_started()
    {
        await Boot();
        using var caller = _rig.Caller();
        var pending = await Filed(_a);
        _rig.Launcher.Hold = new TaskCompletionSource().Task;
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var running = _rig.LaunchRaw(pending, shutdown.Token);
        await LauncherRig.Until(() => _rig.Launcher.Requests.Count == 1);

        await shutdown.CancelAsync();

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
        Assert.Contains(_a, _rig.Launcher.Stops);
        Assert.Empty(_rig.Failures);   // not written at shutdown: the next start's sweep gives the request its 007
    }

    [Fact]
    public async Task Launch_started_names_the_viewers_own_kind_and_label_and_print_has_none()
    {
        await Boot();
        using var caller = _rig.Caller();
        Assert.True(await _rig.Launch(await Filed(_a)));
        _rig.Viewer = new FakeTerminalViewer("print", "Print");
        Assert.True(await _rig.Launch(await Filed(_b)));

        var viewers = _rig.Recorded(EventTypes.LaunchStarted).Select(_rig.Payload<LaunchStarted>).ToDictionary(static s => s.Launch, static s => s.Viewer);

        Expect.Equal(("warp", "Warp"), (viewers[_a].Kind, viewers[_a].Label));
        Expect.Equal(("print", null), (viewers[_b].Kind, viewers[_b].Label));
    }

    [Fact]
    public async Task Launch_time_recheck_writes_launch_failed_010()
    {
        await Boot();
        var claude = AgentId.From("claude-code");
        await _rig.Approve(new AgentSettings(SoftLimit: null, new Dictionary<string, AgentLimits>(StringComparer.Ordinal) { [claude.Value] = new(DailyBudget: 10m) }));
        _rig.Spend.Spent(claude, 1m);
        using var caller = _rig.Caller();
        var pending = await Filed(_a);   // the open saw 1 of 10 dollars
        _rig.Spend.Spent(claude, 10m);   // and the agent spent the rest in the 30 s before the launch

        var launched = await _rig.Launch(pending);

        Assert.False(launched);
        var failed = Assert.Single(_rig.Failures);
        Expect.Equal((SindriErrors.LaunchBudgetReached.Code, _a), (failed.Code, failed.Launch));
        Assert.Empty(_rig.Launcher.Requests);
    }

    [Fact]
    public async Task A_launch_under_its_budget_goes_ahead()
    {
        await Boot();
        var claude = AgentId.From("claude-code");
        await _rig.Approve(new AgentSettings(SoftLimit: null, new Dictionary<string, AgentLimits>(StringComparer.Ordinal) { [claude.Value] = new(DailyBudget: 10m) }));
        _rig.Spend.Spent(claude, 8m);   // soft: a warning at the open, no refusal at the launch
        using var caller = _rig.Caller();

        Assert.True(await _rig.Launch(await Filed(_a)));
    }

    [Fact]
    public async Task A_failed_launch_probes_the_targets_again()
    {
        await Boot();
        using var caller = _rig.Caller();
        _rig.Launcher.FailNextWith(SindriErrors.LaunchViewerFailed.With("no window"));

        _ = await _rig.Launch(await Filed(_a));
        _rig.Slice.Clock.Advance(TimeSpan.FromSeconds(1));
        _rig.Launcher.Probed = _rig.Launcher.Probed with { Host = new HostFacts(HostKind.Tmux, Present: false, Version: null, Problem: "not-installed") };
        _ = await _rig.Tick();

        Expect.Equal(2, _rig.Recorded(EventTypes.LaunchProbed).Count);   // the start-up probe, then the one a failed launch asks for
    }

    [Fact]
    public async Task A_sandbox_refusal_records_its_reason_and_source_in_the_detail_only()
    {
        await Boot();
        using var caller = _rig.Caller();
        _rig.Launcher.FailNextWith(SandboxRefusal.For(SindriErrors.LaunchLoginUnavailable, SandboxReasons.Expired, source: ModelLoginSource.SeparateLogin));

        _ = await _rig.Launch(await Filed(_a));

        var failed = Assert.Single(_rig.Failures);
        Expect.Equal(("SND-LAUNCH-017", "expired", "separate-login"), (failed.Code, failed.Detail?.Reason, failed.Detail?.Source));
        using var wire = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(failed, SliceHarness.Json));
        Expect.True(!wire.RootElement.TryGetProperty("reason", out _) && !wire.RootElement.TryGetProperty("source", out _));   // one place for "why": detail
    }

    [Fact]
    public async Task A_refusal_that_is_not_a_sandbox_one_records_no_reason()
    {
        await Boot();
        using var caller = _rig.Caller();
        _rig.Launcher.FailNextWith(SindriErrors.LaunchViewerFailed.With("no window"));

        _ = await _rig.Launch(await Filed(_a));

        var failed = Assert.Single(_rig.Failures);
        Expect.Equal((null, null), (failed.Detail?.Reason, failed.Detail?.Source));
    }

    [Fact]
    public async Task A_pre_chosen_session_id_is_recorded_on_launch_started()
    {
        await Boot();
        using var caller = _rig.Caller();
        var chosen = SessionId.From("0198f2a1-0000-7000-8000-000000000001");
        _rig.Launcher.PreChosenSession = chosen;

        Assert.True(await _rig.Launch(await Filed(_a)));

        var started = _rig.Payload<LaunchStarted>(Assert.Single(_rig.Recorded(EventTypes.LaunchStarted)));
        Expect.Equal(chosen, started.SessionId);
    }

    [Fact]
    public async Task Probes_at_start_then_every_ten_minutes_and_only_on_change()
    {
        await Boot();   // the first tick probes
        Expect.Equal(1, _rig.Recorded(EventTypes.LaunchProbed).Count);

        _rig.Slice.Clock.Advance(TimeSpan.FromMinutes(9));
        _rig.Launcher.Probed = _rig.Launcher.Probed with { Host = new HostFacts(HostKind.Tmux, Present: false, Version: null, Problem: "not-installed") };
        _ = await _rig.Tick();
        Expect.Equal(1, _rig.Recorded(EventTypes.LaunchProbed).Count);   // not yet due

        _rig.Slice.Clock.Advance(TimeSpan.FromMinutes(2));
        _ = await _rig.Tick();
        Expect.Equal(2, _rig.Recorded(EventTypes.LaunchProbed).Count);

        _rig.Slice.Clock.Advance(TimeSpan.FromMinutes(10));
        _ = await _rig.Tick();
        Expect.Equal(2, _rig.Recorded(EventTypes.LaunchProbed).Count);   // due, nothing changed
    }

    [Fact]
    public async Task A_started_launch_starts_the_lost_timer_before_wrap_ever_beats()
    {
        await Boot();
        using var caller = _rig.Caller();

        Assert.True(await _rig.Launch(await Filed(_a)));
        Assert.Empty(_rig.Liveness.Silent(_rig.Slice.Clock.GetUtcNow() + TimeSpan.FromSeconds(119), LaunchRules.LostAfter));
        var silent = _rig.Liveness.Silent(_rig.Slice.Clock.GetUtcNow() + LaunchRules.LostAfter, LaunchRules.LostAfter);

        Expect.Equal(_a, Assert.Single(silent));
    }
}
