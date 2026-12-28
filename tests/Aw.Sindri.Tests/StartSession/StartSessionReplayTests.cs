using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.StartSession;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.StartSession;

/// <summary>A repeated actId never starts a second agent (issue 7130): after a computer restart its session is gone, and the repeat says that the first agent has ended.</summary>
public sealed class StartSessionReplayTests : IDisposable
{
    private const string Act = "k3j9x0a1";

    private readonly StartRig _r = new();

    public void Dispose() => _r.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static StartSessionRequest Request() => new(RepoName.From("demo"), AgentId.From("claude-code"), "fix the flaky test", Worktree: true, ActId.From(Act));

    private int Recorded() => _r.Base.Store.Events.Count(e => string.Equals(e.Envelope.Type, EventTypes.AgentOp, StringComparison.Ordinal));

    private async Task EndSession() => _ = await _r.Host.Stop(new HostRef(_r.Host.Kind, "sindri-" + Act), Token);

    private void AssertNothingNewWasMade() => Assert.Equal((1, 1, 0, 1), (_r.Host.Started.Count, _r.Worktrees.Names.Count, _r.Host.LiveCount, Recorded()));

    [Fact, Trait("Lane", "unit")]
    public async Task A_replay_after_a_computer_restart_says_that_the_first_agent_has_ended_and_makes_nothing()
    {
        _ = await _r.Service().Handle(Request(), Token);
        await EndSession();
        var later = _r.Restarted();

        var replay = await later.Handle(Request(), Token);
        var again = await later.Handle(Request(), Token);

        Assert.True(replay.IsError && again.IsError);
        Assert.Equal((SindriErrors.AgentStartEnded.Code, SindriErrors.AgentStartEnded.Code), (replay.Error.Code, again.Error.Code));
        AssertNothingNewWasMade();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_replay_in_the_same_process_after_the_session_is_gone_says_that_the_first_agent_has_ended()
    {
        var service = _r.Service();
        _ = await service.Handle(Request(), Token);
        await EndSession();

        var replay = await service.Handle(Request(), Token);

        Assert.True(replay.IsError);
        Assert.Equal(SindriErrors.AgentStartEnded.Code, replay.Error.Code);
        AssertNothingNewWasMade();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_replay_after_a_restart_says_ended_even_when_the_repo_folder_is_gone_now()
    {
        _ = await _r.Service().Handle(Request(), Token);
        await EndSession();
        _r.Checks.Folders.Clear();

        var replay = await _r.Restarted().Handle(Request(), Token);

        Assert.True(replay.IsError);
        Assert.Equal(SindriErrors.AgentStartEnded.Code, replay.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_replay_while_tmux_cannot_be_asked_is_SND_AGENT_020_and_makes_nothing()
    {
        _ = await _r.Service().Handle(Request(), Token);
        _r.Host.PaneLookupFails = true;

        var replay = await _r.Restarted().Handle(Request(), Token);

        Assert.True(replay.IsError);
        Assert.Equal(SindriErrors.AgentPaneUnknown.Code, replay.Error.Code);
        Assert.Equal((1, 1, 1), (_r.Host.Started.Count, _r.Worktrees.Names.Count, Recorded()));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_replay_after_a_restart_in_the_middle_of_a_start_takes_over_the_session_it_left_running()
    {
        var left = new HostSession("sindri-" + Act, StartRig.RepoPath, ["claude"], new Dictionary<string, string>(StringComparer.Ordinal)) { StartMark = StartLaunch.Mark(AgentId.From("claude-code"), StartRig.RepoPath) };
        _ = await _r.Host.Start(left, TimeSpan.FromSeconds(4), Token);   // the first try made it and died before its event was written
        var later = _r.Restarted();

        var replay = await later.Handle(Request(), Token);
        var again = await later.Handle(Request(), Token);

        Assert.True(replay.IsSuccess, replay.IsError ? replay.Error.ToString() : null);
        Assert.Equal(replay.Value, again.Value);
        Assert.Equal((1, 0, 1, 1), (_r.Host.Started.Count, _r.Worktrees.Names.Count, _r.Host.LiveCount, Recorded()));
    }

    private Task<Kernel.Result<HostRef>> LeftBehind(string mark) =>
        _r.Host.Start(
            new HostSession("sindri-" + Act, StartRig.RepoPath, ["claude"], new Dictionary<string, string>(StringComparer.Ordinal)) { StartMark = mark },
            TimeSpan.FromSeconds(4),
            Token).AsTask();

    private void AssertNotTakenOver() => Assert.Equal((0, 1, 0), (_r.Worktrees.Names.Count, _r.Host.LiveCount, Recorded()));

    [Fact, Trait("Lane", "unit")]
    public async Task A_replay_while_the_ledger_cannot_be_read_starts_nothing()
    {
        _ = await _r.Service().Handle(Request(), Token);
        await EndSession();

        var replay = await _r.Service(new StartedSessions(new ReadFailingLedger(_r.Base.Store), _r.Base.Events)).Handle(Request(), Token);

        Assert.True(replay.IsError);
        Assert.Equal(SindriErrors.LedgerUnavailable.Code, replay.Error.Code);
        AssertNothingNewWasMade();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_replay_of_an_agent_that_has_exited_in_its_kept_pane_says_that_it_has_ended()
    {
        var service = _r.Service();
        _ = await service.Handle(Request(), Token);
        _r.Host.End("sindri-" + Act);

        var replay = await service.Handle(Request(), Token);

        Assert.True(replay.IsError);
        Assert.Equal(SindriErrors.AgentStartEnded.Code, replay.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_replay_after_tmux_was_uninstalled_says_that_the_agent_has_ended()
    {
        _ = await _r.Service().Handle(Request(), Token);
        await EndSession();
        _r.Host.TmuxMissing = true;
        _r.Host.AnswersPresence = false;

        var replay = await _r.Restarted().Handle(Request(), Token);

        Assert.True(replay.IsError);
        Assert.Equal(SindriErrors.AgentStartEnded.Code, replay.Error.Code);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("dead", "SND-AGENT-021")]
    [InlineData("cannot-tell", "SND-AGENT-020")]
    [InlineData("no-pane", "SND-AGENT-020")]
    [InlineData("other-agent", "SND-AGENT-021")]
    public async Task A_session_left_behind_that_cannot_be_taken_over_is_refused_and_stays(string how, string code)
    {
        _ = await LeftBehind(StartLaunch.Mark(AgentId.From(how == "other-agent" ? "codex" : "claude-code"), StartRig.RepoPath));
        if (how == "dead")
        {
            _r.Host.End("sindri-" + Act);
        }

        _r.Host.PaneLookupFails = how == "cannot-tell";
        _r.Host.PaneIdFails = how == "no-pane";

        var replay = await _r.Restarted().Handle(Request(), Token);

        Assert.True(replay.IsError);
        Assert.Equal(code, replay.Error.Code);
        AssertNotTakenOver();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_half_made_session_that_cannot_be_ended_keeps_its_worktree()
    {
        _r.Host.Starting = _ => _r.Host.PaneIdFails = true;
        _r.Host.StopFails = true;

        var failed = await _r.Service().Handle(Request(), Token);

        Assert.True(failed.IsError);
        Assert.Equal(SindriErrors.AgentStartFailed.Code, failed.Error.Code);
        Assert.Equal((1, 1), (_r.Host.LiveCount, _r.Worktrees.Live.Count));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_start_whose_event_cannot_be_written_because_the_gate_is_busy_says_so_in_the_log()
    {
        _r.Gate.Busy = true;

        var started = await _r.Service().Handle(Request(), Token);

        Assert.True(started.IsSuccess, started.IsError ? started.Error.ToString() : null);
        Assert.Contains(_r.RecordLog.Lines, l => l.Contains(Act, StringComparison.Ordinal));
    }
}
