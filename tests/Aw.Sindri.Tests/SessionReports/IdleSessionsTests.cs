using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Workflow;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Core.Workflow.Ids;
using Aw.Sindri.Features.SweepLostSessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Sessions;
using static Aw.Sindri.Tests.Sessions.SessionData;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>The idle sweep: a Step session whose agent ended its turn with no report ends as idle after 120 s, unless a person took the Step over.</summary>
[Lane(TestLane.Unit)]
public sealed class IdleSessionsTests
{
    private readonly SessionHarness _s = new();
    private readonly FakeHostedSessions _hosted = new();
    private readonly InstanceReads _instances = new();
    private readonly FakeSessionNudges _nudges = new();
    private readonly FakeLauncher _launcher = new();
    private readonly FakeSessionHost _host = new();
    private readonly InMemorySessionSnapshot _snapshot = new();
    private static readonly InstanceAddress _step = InstanceAddress.From("ITM-1/step/1");

    /// <summary>The instance a Step launch belongs to, as the engine reads it: taken over or not, or unreadable.</summary>
    private sealed class InstanceReads : IInstanceReader
    {
        public string? TakenOverBy { get; set; }

        public bool Fail { get; set; }

        public ValueTask<Result<InstanceView>> Get(InstanceAddress address, CancellationToken cancellationToken)
        {
            if (Fail)
            {
                return ValueTask.FromResult<Result<InstanceView>>(WorkflowErrors.InstanceNotFound.With(address.Value));
            }

            var recipe = new RecipeVersion(RecipeId.From("workflow.step"), 1, RecipeHash.From("sha256:" + new string('a', 64)));
            return ValueTask.FromResult<Result<InstanceView>>(new InstanceView(address, recipe, "produce", KnownInstants.Epoch)
            {
                Id = WorkflowInstanceId.Of(address),
                TakenOverBy = TakenOverBy,
            });
        }
    }

    private async Task<int> SweepAfterTurnEnded(string? takenOverBy = null, bool unreadable = false)
    {
        await _s.Started(instance: _step);
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        _s.Files.EndTurn(A.FirstLaunchId, _s.Now);
        (_instances.TakenOverBy, _instances.Fail) = (takenOverBy, unreadable);
        _s.Views.Slice.Clock.Advance(TimeSpan.FromSeconds(121));
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        return await Sweeper().Sweep(Token);
    }

    // why: the session's turn failed, so it gets the re-prompt, but not on top of a card reply that is being typed (issue 5823)
    [Fact]
    public async Task A_session_something_is_typing_into_is_nudged_on_a_later_sweep()
    {
        await _s.Started(instance: _step);
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        _s.Files.FailTurn(A.FirstLaunchId, _s.Now);
        _s.Views.Slice.Clock.Advance(TimeSpan.FromSeconds(121));
        _nudges.Typing = true;

        _ = await Sweeper().Sweep(Token);
        Assert.Empty(_nudges.Sent);
        Assert.Null(_s.Files.NudgedAt(A.FirstLaunchId));

        _nudges.Typing = false;
        _ = await Sweeper().Sweep(Token);
        _ = Assert.Single(_nudges.Sent);
    }

    // why: the launch row says whose session it is, so this holds after a restart of Sindri too: nothing here was noted when the session started
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task A_resumed_session_ends_as_idle_only_when_it_is_a_Step(bool step, int ended)
    {
        await _s.Started(instance: step ? _step : null, mode: LaunchMode.Resume);
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        _s.Files.EndTurn(A.FirstLaunchId, _s.Now);
        _s.Views.Slice.Clock.Advance(TimeSpan.FromSeconds(121));
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);

        Expect.Equal(ended, await Sweeper().Sweep(Token));
    }

    // why: only the launch of a wake names the conversation it continues, so only that one is Sindri's to end (issue 6752)
    private async Task<int> SweepWoken(bool failed = false, bool toolRuns = false, bool open = false)
    {
        await _s.Started(mode: LaunchMode.Resume, resumes: LaunchId.From("LCH-" + new string('e', 32)));
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        if (failed)
        {
            _s.Files.FailTurn(A.FirstLaunchId, _s.Now);
        }
        else
        {
            _s.Files.EndTurn(A.FirstLaunchId, _s.Now);
        }

        if (toolRuns)
        {
            _s.Files.SetToolRunning(A.FirstLaunchId, running: true);
        }

        if (open)
        {
            var session = new HostSession(LaunchSessionName.For(A.FirstLaunchId), "/", ["claude"], new Dictionary<string, string>(StringComparer.Ordinal));
            _host.AttachClient((await _host.Start(session, TimeSpan.FromSeconds(1), Token)).Value);
        }

        _s.Views.Slice.Clock.Advance(TimeSpan.FromSeconds(121));
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        return await Sweeper().Sweep(Token);
    }

    [Fact]
    public async Task A_session_a_wake_resumed_ends_as_idle_and_its_session_is_stopped()
    {
        Expect.Equal(1, await SweepWoken());
        Assert.Equal([A.FirstLaunchId], _launcher.Stops);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_session_a_wake_resumed_stays_while_it_works_or_a_person_has_it_open(bool toolRuns, bool open)
    {
        Expect.Equal(0, await SweepWoken(toolRuns: toolRuns, open: open));
        Assert.Empty(_launcher.Stops);
    }

    // why: the re-prompt tells a Step's agent to report to its workflow, and a resumed session has none
    [Fact]
    public async Task A_session_a_wake_resumed_is_never_typed_the_re_prompt_of_a_Step()
    {
        _ = await SweepWoken(failed: true);

        Assert.Empty(_nudges.Sent);
        _ = Assert.NotNull(_s.Files.NudgedAt(A.FirstLaunchId));
    }

    [Fact]
    public async Task A_Step_not_taken_over_ends_as_idle_when_its_instance_is_read() => Expect.Equal(1, await SweepAfterTurnEnded());

    [Fact]
    public async Task A_Step_a_person_took_over_is_never_ended_as_idle()
    {
        Expect.Equal(0, await SweepAfterTurnEnded(takenOverBy: "human:desk"));
        Expect.Equal(0, _s.Views.Slice.Store.Events.Count);
        Expect.Equal(0, await Sweeper().Sweep(Token));   // still held on the next sweep

        _instances.TakenOverBy = null;   // handed back: the turn has been over all along
        Expect.Equal(1, await Sweeper().Sweep(Token));
    }

    [Fact]
    public async Task A_Step_whose_instance_cannot_be_read_is_not_ended_as_idle() => Expect.Equal(0, await SweepAfterTurnEnded(unreadable: true));

    [Fact]
    public async Task A_turn_that_ended_120s_ago_with_no_report_ends_the_session_as_idle_while_it_still_beats()
    {
        await _s.Started(instance: _step);
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        _s.Files.EndTurn(A.FirstLaunchId, _s.Now);

        _s.Views.Slice.Clock.Advance(TimeSpan.FromSeconds(119));
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        var early = await Sweeper().Sweep(Token);
        _s.Views.Slice.Clock.Advance(TimeSpan.FromSeconds(1));
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        var swept = await Sweeper().Sweep(Token);

        Expect.Equal((0, 1), (early, swept));
        var recorded = Assert.Single(_s.Views.Slice.Store.Events);
        var payload = _s.Views.Slice.Events.Payload<SessionEnded>(recorded).Value;
        Expect.Equal(($"session.ended:{A.FirstLaunchId.Value}", SessionEndReason.Idle, null), (recorded.IdempotencyKey, payload.Reason, payload.ExitCode));
        Expect.Equal(A.FirstLaunchId, Assert.Single(_hosted.Forgotten));
    }

    [Fact]
    public async Task A_new_turn_starts_the_idle_clock_over()
    {
        await _s.Started(instance: _step);
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        _s.Files.EndTurn(A.FirstLaunchId, _s.Now);
        _s.Views.Slice.Clock.Advance(TimeSpan.FromSeconds(100));
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        _s.Files.StartTurn(A.FirstLaunchId);
        _s.Views.Slice.Clock.Advance(TimeSpan.FromSeconds(100));
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        _s.Files.EndTurn(A.FirstLaunchId, _s.Now);
        _s.Views.Slice.Clock.Advance(TimeSpan.FromSeconds(100));
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);

        Expect.Equal(0, await Sweeper().Sweep(Token));
        Expect.Equal(0, _s.Views.Slice.Store.Events.Count);
    }

    [Fact]
    public async Task A_session_whose_turn_never_ended_is_never_idle()
    {
        await _s.Started(instance: _step);
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        for (var minute = 0; minute < 5; minute++)
        {
            _s.Views.Slice.Clock.Advance(TimeSpan.FromSeconds(60));
            _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
            Expect.Equal(0, await Sweeper().Sweep(Token));
        }

        Expect.Equal(0, _s.Views.Slice.Store.Events.Count);
    }

    private async Task Started_and_stopped_on_an_API_error()
    {
        await _s.Started(instance: _step);
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        _s.Files.FailTurn(A.FirstLaunchId, _s.Now);
    }

    private async Task<int> SweepAfter(TimeSpan wait)
    {
        _s.Views.Slice.Clock.Advance(wait);
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        return await Sweeper().Sweep(Token);
    }

    [Fact]
    public async Task A_session_an_API_error_stopped_is_typed_one_re_prompt_after_120s_and_ended_only_if_it_stays_idle_10_min_more()
    {
        await Started_and_stopped_on_an_API_error();

        var early = await SweepAfter(TimeSpan.FromSeconds(119));
        var nudged = await SweepAfter(TimeSpan.FromSeconds(1));
        var later = await SweepAfter(TimeSpan.FromMinutes(9));   // 9 min after the nudge: still waiting
        var ended = await SweepAfter(TimeSpan.FromMinutes(1));

        Expect.Equal((0, 0, 0, 1), (early, nudged, later, ended));
        Expect.Equal(A.FirstLaunchId, Assert.Single(_nudges.Sent).Launch);
        var payload = _s.Views.Slice.Events.Payload<SessionEnded>(Assert.Single(_s.Views.Slice.Store.Events)).Value;
        Expect.Equal(SessionEndReason.Idle, payload.Reason);
    }

    [Fact]
    public async Task A_session_that_works_again_after_the_re_prompt_is_not_ended()
    {
        await Started_and_stopped_on_an_API_error();
        _ = await SweepAfter(TimeSpan.FromSeconds(120));

        _s.Files.StartTurn(A.FirstLaunchId);   // the re-prompt started a turn: the prompt hook deleted the marker
        var swept = await SweepAfter(TimeSpan.FromMinutes(30));

        Expect.Equal((0, 0, 1), (swept, _s.Views.Slice.Store.Events.Count, _nudges.Sent.Count));
    }

    [Fact]
    public async Task A_host_that_cannot_type_still_counts_as_nudged_so_the_session_ends_10_min_later()
    {
        _nudges.Accepts = false;
        await Started_and_stopped_on_an_API_error();

        _ = await SweepAfter(TimeSpan.FromSeconds(120));
        var ended = await SweepAfter(TimeSpan.FromMinutes(10));

        Expect.Equal((1, 1), (ended, _nudges.Sent.Count));
    }

    [Fact]
    public async Task A_session_whose_turn_ended_with_background_work_running_is_not_ended_until_that_work_is_over()   // issue 6198
    {
        await _s.Started(instance: _step);
        _s.Files.SetBackgroundRunning(A.FirstLaunchId, running: true);
        _s.Files.EndTurn(A.FirstLaunchId, _s.Now);
        _s.Views.Slice.Clock.Advance(TimeSpan.FromMinutes(40));
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);

        Expect.Equal(0, await Sweeper().Sweep(Token));
        Expect.Equal(0, await Sweeper().Sweep(Token));
        var (_, reminder) = Assert.Single(_nudges.Sent);   // one reminder after 10 min, never an end: an agent may wait on a server it forgot
        Assert.Contains("background work", reminder, StringComparison.Ordinal);

        _s.Files.SetBackgroundRunning(A.FirstLaunchId, running: false);
        Expect.Equal(1, await Sweeper().Sweep(Token));
    }

    [Fact]
    public async Task A_session_waiting_on_background_work_for_less_than_10_min_is_left_alone()   // issue 6198
    {
        await _s.Started(instance: _step);
        _s.Files.SetBackgroundRunning(A.FirstLaunchId, running: true);
        _s.Files.EndTurn(A.FirstLaunchId, _s.Now);
        _s.Views.Slice.Clock.Advance(TimeSpan.FromMinutes(9));
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);

        Expect.Equal(0, await Sweeper().Sweep(Token));
        Assert.Empty(_nudges.Sent);
    }

    [Fact]
    public async Task The_background_reminder_does_not_use_up_the_re_prompt_an_API_error_gets()   // issue 6198
    {
        await _s.Started(instance: _step);
        _s.Files.SetBackgroundRunning(A.FirstLaunchId, running: true);
        _s.Files.EndTurn(A.FirstLaunchId, _s.Now);
        _ = await SweepAfter(TimeSpan.FromMinutes(11));

        _s.Files.SetBackgroundRunning(A.FirstLaunchId, running: false);
        _s.Files.StartTurn(A.FirstLaunchId);
        _s.Files.FailTurn(A.FirstLaunchId, _s.Now);

        Expect.Equal(0, await SweepAfter(TimeSpan.FromSeconds(121)));
        Expect.Equal(2, _nudges.Sent.Count);
    }

    [Fact]
    public async Task A_session_with_a_tool_call_in_flight_is_never_nudged_or_ended()
    {
        await Started_and_stopped_on_an_API_error();
        _s.Files.SetToolRunning(A.FirstLaunchId, running: true);   // a 20-minute 'dotnet test'

        var swept = await SweepAfter(TimeSpan.FromMinutes(30));

        Expect.Equal((0, 0, 0), (swept, _nudges.Sent.Count, _s.Views.Slice.Store.Events.Count));
    }

    [Fact]
    public async Task A_session_the_collector_reads_as_idle_from_its_own_record_is_nudged_at_10_min_and_one_the_collector_only_guesses_is_not()
    {
        await _s.Started(instance: _step);
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        var since = _s.Now;
        void Publish(bool estimated) => _snapshot.Publish(new SessionSnapshot(
            [new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From("aaaaaaaa-0000-4000-8000-000000000001")), 1, 1, SessionState.Idle, StateSource.Record, since) { LaunchId = A.FirstLaunchId, Estimated = estimated }],
            [], [], _s.Now));

        _s.Views.Slice.Clock.Advance(TimeSpan.FromMinutes(10));
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        Publish(estimated: true);
        _ = await Sweeper().Sweep(Token);
        var guessed = _s.Files.NudgedAt(A.FirstLaunchId);
        Publish(estimated: false);
        _ = await Sweeper().Sweep(Token);

        // why: with no finished turn it only counts as reminded; what is typed there would answer whatever the agent asks
        Expect.Equal((false, true, 0), (guessed is not null, _s.Files.NudgedAt(A.FirstLaunchId) is not null, _nudges.Sent.Count));
    }

    [Fact]
    public async Task An_agent_with_no_finished_turn_is_typed_nothing_and_still_ends_10_min_after_it_counted_as_reminded()
    {
        await _s.Started(instance: _step);
        var since = _s.Now;
        var ended = 0;
        foreach (var wait in (TimeSpan[])[TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(10)])
        {
            _s.Views.Slice.Clock.Advance(wait);
            _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
            _snapshot.Publish(new SessionSnapshot(
                [new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From("aaaaaaaa-0000-4000-8000-000000000001")), 1, 1, SessionState.Idle, StateSource.Record, since) { LaunchId = A.FirstLaunchId }],
                [], [], _s.Now));
            ended += await Sweeper().Sweep(Token);
        }

        Expect.Equal((0, 1), (_nudges.Sent.Count, ended));
    }

    // why: the hook file is newer than Claude's own record in a long turn, so what it says after a summary decides whether the agent is ended (issue 7003)
    [Theory]
    [InlineData(HookState.Running, 0)]
    [InlineData(HookState.Idle, 1)]
    public async Task A_long_turn_whose_hook_file_still_says_running_is_never_ended_as_idle(HookState file, int ended)
    {
        await _s.Started(instance: _step);
        var id = SessionId.From("aaaaaaaa-0000-4000-8000-000000000010");
        var collector = new CollectorHarness();
        _ = collector.Fake.With(Proc(10, 1, "claude", argv0: "claude"), new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_SINDRI_LAUNCH"] = A.FirstLaunchId.Value }, cwd: "/w/api");
        _ = collector.Records.With(new ClaudeRecord(10, "100") { Session = id, Kind = "interactive", Cwd = "/w/api", Status = "busy", StatusUpdatedAt = _s.Now - TimeSpan.FromMinutes(5) });
        _ = collector.Fleet.With(new FleetStateFile(AgentId.From("claude-code"), id, file, _s.Now));
        _ = await collector.Pass();
        var read = collector.Snapshot.Current!;

        var swept = 0;
        foreach (var wait in (TimeSpan[])[TimeSpan.FromMinutes(11), TimeSpan.FromMinutes(11)])
        {
            _s.Views.Slice.Clock.Advance(wait);
            _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
            _snapshot.Publish(read with { ObservedAt = _s.Now });   // every later pass looks like this one
            swept += await Sweeper().Sweep(Token);
        }

        Expect.Equal((A.FirstLaunchId, ended), (Assert.Single(read.Sessions).LaunchId, swept));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_agent_that_was_idle_and_cannot_be_read_any_more_is_not_re_prompted_or_ended()
    {
        await Started_and_stopped_on_an_API_error();
        var fake = new FakeProcessTable();
        using var table = new StuckTable(fake);
        var collector = new CollectorHarness(processes: table);
        _ = fake.With(Proc(10, 1, "claude", argv0: "claude"), new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_SINDRI_LAUNCH"] = A.FirstLaunchId.Value }, cwd: "/w/api");
        _ = collector.Records.With(new ClaudeRecord(10, "100") { Session = SessionId.From("aaaaaaaa-0000-4000-8000-000000000010"), Kind = "interactive", Cwd = "/w/api", Status = "idle", StatusUpdatedAt = _s.Now });
        _ = await collector.Pass();
        table.StickEnvironment(10);
        var pass = collector.Pass(TimeSpan.FromSeconds(1));
        await table.Environments.Reached(1);
        collector.Base.Clock.Advance(TimeSpan.FromMilliseconds(250));
        _ = await pass;
        table.Release();
        var read = collector.Snapshot.Current!;

        var sent = 0;
        foreach (var wait in (TimeSpan[])[TimeSpan.FromMinutes(11), TimeSpan.FromMinutes(11)])
        {
            _s.Views.Slice.Clock.Advance(wait);
            _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
            _snapshot.Publish(read with { ObservedAt = _s.Now });   // every later pass looks like this one
            _s.Files.StartTurn(A.FirstLaunchId);                   // it works again: no failed-turn marker
            sent += await Sweeper().Sweep(Token);
        }

        Assert.Equal(A.FirstLaunchId, Assert.Single(read.Sessions).LaunchId);   // the row stays
        Expect.Equal((SessionState.Unknown, 0, 0), (read.Sessions[0].State, sent, _nudges.Sent.Count));
    }

    private IdleSessions Sweeper() => new(_s.Liveness, _s.Events(), _s.Views.Slice.Clock, _hosted, _nudges, new IdleReads(_s.Files, _snapshot), new StepTakeovers(new LaunchViews(_s.Views.Views), _instances, host: _host, launcher: _launcher));
}
