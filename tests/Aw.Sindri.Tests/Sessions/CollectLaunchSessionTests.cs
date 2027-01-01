using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Sessions;
using static Aw.Sindri.Tests.Sessions.SessionData;
using static Aw.Sindri.Tests.Sessions.SessionHostData;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>A launch in a sandbox: its hook can't read the agent's pid, so the session Sindri chose for the launch joins the process to the state file (#7564).</summary>
[Lane(TestLane.Unit)]
public sealed class CollectLaunchSessionTests
{
    private const string Launch = "LCH-00000000000000000000000000000001";
    private const string Chosen = "3970893f-1c2d-4e5f-8a9b-0c1d2e3f4a5b";
    private readonly CollectorHarness _c = new();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_launch_whose_state_file_has_no_pid_is_its_session_and_asks(bool reported)
    {
        _c.Launches.Started(LaunchId.From(Launch), Chosen, reported: reported);
        Process(10);
        File();

        var session = Assert.Single(await Sessions());

        Assert.Equal(("claude-code/" + Chosen, true, SessionState.Asking, "AskUserQuestion"), (session.Ref.ToString(), session.IdKnown, session.State, session.Tool));
        Assert.Equal(AskingReason.Approval, session.Reason);
    }

    [Fact]
    public async Task A_state_file_with_another_pid_stays_refused()
    {
        _c.Launches.Started(LaunchId.From(Launch), Chosen);
        Process(10);
        File(f => f with { AgentPid = 11, AgentStartTicks = 100 });

        await StaysUnjoined();
    }

    [Fact]
    public async Task A_process_that_is_no_launch_stays_unjoined()
    {
        _c.Launches.Started(LaunchId.From(Launch), Chosen);
        _ = _c.Fake.With(Agent(10), Env());
        File();

        await StaysUnjoined();
    }

    [Fact]
    public async Task A_state_file_written_before_the_process_started_is_an_earlier_runs()
    {
        _c.Launches.Started(LaunchId.From(Launch), Chosen);
        Process(10);
        File(f => f with { At = _c.Now.AddHours(-1) });

        await StaysUnjoined();
    }

    [Fact]
    public async Task An_ended_state_file_does_not_name_a_running_process()
    {
        _c.Launches.Started(LaunchId.From(Launch), Chosen);
        Process(10);
        File(f => f with { State = HookState.Ended, Reason = null, Tool = null });

        await StaysUnjoined();
    }

    [Fact]
    public async Task Two_processes_of_one_launch_are_not_told_apart_so_neither_joins()
    {
        _c.Launches.Started(LaunchId.From(Launch), Chosen);
        Process(10);
        Process(11);
        File();

        Assert.All(await Sessions(), static s => Assert.False(s.IdKnown));
    }

    [Fact]
    public async Task An_identified_second_process_of_the_launch_does_not_hide_the_asking_one()
    {
        _c.Launches.Started(LaunchId.From(Launch), Chosen);
        Process(10);
        Process(11);
        File();
        _ = _c.Fleet.With(Hook(HookState.Running, _c.Now) with { AgentPid = 11, AgentStartTicks = 100 });

        var asking = Assert.Single(await Sessions(), static s => s.Pid == 10);

        Assert.Equal(("claude-code/" + Chosen, SessionState.Asking), (asking.Ref.ToString(), asking.State));
    }

    [Fact]
    public async Task A_process_already_listed_under_the_launchs_session_keeps_it()
    {
        _c.Launches.Started(LaunchId.From(Launch), Chosen);
        Process(10);
        Process(11);
        File();
        _ = _c.Records.With(Record("busy", _c.Now, pid: 11) with { Session = Core.Ids.SessionId.From(Chosen), Kind = "interactive" });

        var other = Assert.Single(await Sessions(), static s => s.Pid == 10);

        Assert.False(other.IdKnown);
    }

    [Fact]
    public async Task An_old_and_a_resumed_process_of_one_session_give_it_to_the_newest()
    {
        const string resumed = "LCH-00000000000000000000000000000002";
        _c.Launches.Started(LaunchId.From(Launch), Chosen);
        _c.Launches.Started(LaunchId.From(resumed), Chosen);
        Process(10, started: TimeSpan.FromMinutes(10));
        Process(11, resumed);
        File();

        var named = Assert.Single(await Sessions(), static s => s.IdKnown);

        Assert.Equal(11, named.Pid);
    }

    [Fact]
    public async Task A_state_file_that_was_not_read_again_gives_the_name_and_no_state()
    {
        _c.Launches.Started(LaunchId.From(Launch), Chosen);
        var environment = Env(("AW_SINDRI_LAUNCH", Launch));
        var unnamed = new Candidate(Agent(10) with { StartedAt = _c.Now.AddMinutes(-5) }, Claude, Core.Ids.SessionId.OfProcess(10, 100), IdKnown: false, environment);
        var other = new Candidate(Agent(11), Claude, Core.Ids.SessionId.From("s1"), IdKnown: true, environment);   // its own file was not read again either
        var file = Hook(HookState.Asking, _c.Now) with { Session = Core.Ids.SessionId.From(Chosen) };

        var joined = await _c.LaunchSessions.Join(new Discovered([unnamed, other], [], Good: true) { Pidless = [file], OldHooks = true }, TestContext.Current.CancellationToken);

        Assert.Equal((Chosen, true, null), (joined[0].Session.Value, joined[0].IdKnown, joined[0].Hook));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_codex_that_names_another_rollout_than_the_launchs_keeps_it(bool oldHooks)
    {
        var (joined, rollout) = await JoinCodex(Chosen, "0199-after-new", oldHooks);

        Assert.Equal((rollout, true, null), (joined.Session.Value, joined.IdKnown, joined.Hook));
    }

    [Fact]
    public async Task A_codex_that_names_the_launchs_rollout_gets_its_state()
    {
        var (joined, rollout) = await JoinCodex(Chosen, Chosen, oldHooks: false);

        Assert.Equal((rollout, HookState.Asking), (joined.Session.Value, joined.Hook?.State));
    }

    // a Codex that its open rollout file named, in a launch of 'row' whose state file has no pid
    private async Task<(Candidate Joined, string Rollout)> JoinCodex(string row, string rollout, bool oldHooks)
    {
        _c.Launches.Started(LaunchId.From(Launch), row, agent: "codex");
        var named = new Candidate(Agent(10) with { StartedAt = _c.Now.AddMinutes(-5) }, Codex, Core.Ids.SessionId.From(rollout), IdKnown: true, Env(("AW_SINDRI_LAUNCH", Launch)));
        var file = Hook(HookState.Asking, _c.Now) with { Provider = Codex.Id, Session = Core.Ids.SessionId.From(row) };

        var joined = await _c.LaunchSessions.Join(new Discovered([named], [], Good: true) { Pidless = [file], OldHooks = oldHooks }, TestContext.Current.CancellationToken);

        return (joined[0], rollout);
    }

    [Fact]
    public async Task Another_agents_process_in_a_launch_does_not_take_the_launchs_session()
    {
        _c.Launches.Started(LaunchId.From(Launch), Chosen, agent: "codex");
        Process(10);
        File();

        await StaysUnjoined();
    }

    [Fact]
    public async Task A_table_without_wall_clock_starts_joins_as_before()
    {
        _c.Launches.Started(LaunchId.From(Launch), Chosen);
        _ = _c.Fake.With(Agent(10), Env(("AW_SINDRI_LAUNCH", Launch)));
        File();

        await StaysUnjoined();
    }

    private static ProcessEntry Agent(int pid) => Proc(pid, 1, "claude", argv0: "claude");

    private void Process(int pid, string launch = Launch, TimeSpan? started = null) =>
        _ = _c.Fake.With(Agent(pid) with { StartedAt = _c.Now - (started ?? TimeSpan.FromMinutes(5)) }, Env(("AW_SINDRI_LAUNCH", launch)));

    private void File(Func<FleetStateFile, FleetStateFile>? with = null)
    {
        var file = Hook(HookState.Asking, _c.Now, AskingReason.Approval, "AskUserQuestion") with { Session = Core.Ids.SessionId.From(Chosen), AgentPid = null, AgentStartTicks = null };
        _ = _c.Fleet.With(with is null ? file : with(file));
    }

    private async Task<IReadOnlyList<ObservedSession>> Sessions()
    {
        _ = await _c.Pass();
        return _c.Snapshot.Current!.Sessions;
    }

    private async Task StaysUnjoined()
    {
        var session = Assert.Single(await Sessions());
        Assert.Equal((false, SessionState.Unknown), (session.IdKnown, session.State));
    }
}
