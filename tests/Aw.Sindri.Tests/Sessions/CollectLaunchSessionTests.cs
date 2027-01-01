using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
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
    [InlineData(LaunchMode.Open)]
    [InlineData(LaunchMode.Resume)]
    public async Task A_launch_whose_state_file_has_no_pid_is_its_session_and_asks(LaunchMode mode)
    {
        _c.Launches.Started(LaunchId.From(Launch), Chosen, mode);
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
        _c.Launches.Started(LaunchId.From(Launch), Chosen, LaunchMode.Resume);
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

    private void Process(int pid) => _ = _c.Fake.With(Agent(pid) with { StartedAt = _c.Now.AddMinutes(-5) }, Env(("AW_SINDRI_LAUNCH", Launch)));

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
