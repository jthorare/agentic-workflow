using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.StartSession;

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
        _r.Host.ExistsAnswersFalse = true;

        var replay = await _r.Restarted().Handle(Request(), Token);

        Assert.True(replay.IsError);
        Assert.Equal(SindriErrors.AgentPaneUnknown.Code, replay.Error.Code);
        Assert.Equal((1, 1, 1), (_r.Host.Started.Count, _r.Worktrees.Names.Count, Recorded()));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_replay_after_a_restart_in_the_middle_of_a_start_takes_over_the_session_it_left_running()
    {
        var left = new HostSession("sindri-" + Act, StartRig.RepoPath, ["claude"], new Dictionary<string, string>(StringComparer.Ordinal));
        _ = await _r.Host.Start(left, TimeSpan.FromSeconds(4), Token);   // the first try made it and died before its event was written
        var later = _r.Restarted();

        var replay = await later.Handle(Request(), Token);
        var again = await later.Handle(Request(), Token);

        Assert.True(replay.IsSuccess, replay.IsError ? replay.Error.ToString() : null);
        Assert.Equal(replay.Value, again.Value);
        Assert.Equal((1, 0, 1, 1), (_r.Host.Started.Count, _r.Worktrees.Names.Count, _r.Host.LiveCount, Recorded()));
    }
}
