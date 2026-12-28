using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.StopSession;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.ListSessions;
using Aw.Sindri.Tests.Sessions;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.StopSession;

/// <summary>Issue 7150: a person stops one agent that Sindri started, and the answer says what became of it.</summary>
[Lane(TestLane.Unit)]
public sealed class StopSessionServiceTests
{
    private static readonly LaunchId _launch = LaunchId.From(SessionsRig.Launch);

    private readonly SessionsRig _r = new();
    private readonly FakeAgentProcesses _processes = new();
    private readonly FakeLauncher _launcher = new();
    private readonly LaunchLiveness _liveness = new();
    private readonly FakeTimeProvider _clock = new() { AutoAdvanceAmount = TimeSpan.Zero };

    private static ObservedSession Agent => SessionsRig.Cursor();

    private StoppableSessions Sessions => new(_r.Snapshot, _r.LaunchViews, _processes);

    private Task<Result<StopSessionResponse>> Stop(SessionRef? agent = null) =>
        new StopSessionService(Sessions, _processes, _launcher, _liveness, _r.Base.Callers, _clock).Handle(new StopSessionRequest(agent ?? Agent.Ref), SessionsRig.Token).AsTask();

    private void Run(params ObservedSession[] sessions)
    {
        _ = _r.Publish(sessions);
        foreach (var session in sessions)
        {
            _processes.Start(session.Pid, session.StartTicks);
        }
    }

    [Fact]
    public async Task An_agent_that_ends_when_asked_is_stopped_and_recorded_as_a_persons_stop()
    {
        Run(SessionsRig.Claude(), Agent);
        using var human = _r.Human();

        var answer = await Stop();

        Assert.Equal("ended", answer.Value.Outcome);
        Assert.Equal([Agent.Pid], _processes.Asked);
        Assert.Equal([_launch], _launcher.Stops);
        Assert.Equal(SessionEndReason.Stopped, _liveness.EndedBy(_launch));
        Assert.True(_processes.Runs(SessionsRig.Claude().Pid, SessionsRig.Claude().StartTicks, SessionsRig.Token));
    }

    [Fact]
    public async Task An_agent_that_goes_on_gets_five_seconds_before_its_terminal_is_ended()
    {
        Run(Agent);
        _processes.Ignores = true;
        using var human = _r.Human();

        var stop = Stop();
        _clock.Advance(StopSessionService.Patience - TimeSpan.FromMilliseconds(200));
        Assert.Empty(_launcher.Stops);
        _launcher.OnStop = _ => _processes.End(Agent.Pid);
        while (!stop.IsCompleted)
        {
            _clock.Advance(TimeSpan.FromMilliseconds(100));
            await Task.Yield();
        }

        Assert.Equal("ended", (await stop).Value.Outcome);
        Assert.Equal([_launch], _launcher.Stops);
    }

    [Fact]
    public async Task A_terminal_that_does_not_end_is_an_answer_that_says_why_and_no_stop_is_recorded_later()
    {
        Run(Agent);
        _launcher.StopError = SindriErrors.LaunchTimedOut.With("tmux did not answer");
        using var human = _r.Human();

        var answer = await Stop();

        Assert.Equal("SND-SESSION-410", answer.Error.Code);
        Assert.Contains("tmux did not answer", answer.Error.Message, StringComparison.Ordinal);
        Assert.Null(_liveness.EndedBy(_launch));
    }

    [Fact]
    public async Task An_agent_that_has_ended_is_gone_and_nothing_is_signalled()
    {
        _ = _r.Publish([SessionsRig.Claude()], [new EndedSession(Agent, SessionData.T0)]);
        using var human = _r.Human();
        var listedAsEnded = await Stop();

        _ = _r.Publish([Agent]);   // the list is some seconds old: its process is gone
        var listedAsRunning = await Stop();

        Assert.Equal(["gone", "gone"], [listedAsEnded.Value.Outcome, listedAsRunning.Value.Outcome]);
        Assert.Empty(_processes.Asked);
        Assert.Empty(_launcher.Stops);
    }

    [Fact]
    public async Task An_unknown_agent_and_one_that_Sindri_did_not_start_are_left_alone()
    {
        Run(SessionsRig.Claude());
        using var human = _r.Human();

        var unknown = await Stop(new SessionRef(AgentId.From("codex"), SessionId.From("not-here")));
        var foreign = await Stop(SessionsRig.Claude().Ref);

        Assert.Equal(["SND-SESSION-404", "SND-SESSION-410"], [unknown.Error.Code, foreign.Error.Code]);
        Assert.Contains("didn't start", foreign.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_processes.Asked);
    }

    [Fact]
    public async Task An_agent_inside_another_agents_terminal_is_refused_and_the_outer_one_is_not()
    {
        var outer = SessionsRig.Claude() with { LaunchId = _launch };
        var inner = Agent;
        Run(outer, inner);
        await _r.Launches.Item(RepoName.From("api"));
        await _r.Launches.Request(_launch);
        await _r.Launches.Start(_launch, session: outer.Ref.Id);
        using var human = _r.Human();

        var refused = await Stop(inner.Ref);
        var stopped = await Stop(outer.Ref);

        Assert.Equal(("SND-SESSION-410", "ended"), (refused.Error.Code, stopped.Value.Outcome));
    }

    [Fact]
    public async Task The_name_of_its_terminal_finds_it_too()
    {
        Run(Agent);
        using var human = _r.Human();

        Assert.Equal("ended", (await Stop(new SessionRef(Agent.Ref.Provider, SessionId.From(LaunchSessionName.For(_launch))))).Value.Outcome);
    }

    [Fact]
    public async Task Only_a_person_at_the_computer_stops_an_agent_or_reads_what_it_runs()
    {
        Run(Agent);
        _processes.Running = ["npm run dev"];

        List<string> codes = [];
        foreach (var enter in (Func<IDisposable>[])[() => _r.SessionOf("api"), _r.SessionWithoutRepo, () => _r.Base.Callers.Enter(A.Caller().Mate().Build()), _r.PairedDevice])
        {
            using var caller = enter();
            codes.Add((await Stop()).Error.Code);
            codes.Add((await Commands()).Error.Code);
        }

        Assert.All(codes, static code => Assert.Equal("SND-AUTH-002", code));
        Assert.Empty(_processes.Asked);
        Assert.Empty(_launcher.Stops);
    }

    private Task<Result<GetSessionCommandsResponse>> Commands() =>
        new GetSessionCommandsService(Sessions, _processes, new PassThroughScrubber(), _r.Base.Callers).Handle(new GetSessionCommandsRequest(Agent.Ref), SessionsRig.Token).AsTask();

    [Fact]
    public async Task What_it_still_runs_is_named_cut_and_counted()
    {
        Run(Agent);
        _processes.Running = ["npm run dev", "echo a\necho b", new string('x', 200), "four", "five"];
        using var human = _r.Human();

        var answer = (await Commands()).Value;

        Assert.Equal((3, 2, "npm run dev"), (answer.Commands.Count, answer.More, answer.Commands[0]));
        Assert.All(answer.Commands, static c => Assert.True(c.Length <= 61 && !c.Contains('\n', StringComparison.Ordinal), c));
    }

    [Fact]
    public async Task Processes_that_cant_be_read_are_an_error_and_not_an_empty_list()
    {
        Run(Agent);
        _processes.Running = null;
        using var human = _r.Human();

        Assert.Equal("SND-SESSION-002", (await Commands()).Error.Code);
    }
}
