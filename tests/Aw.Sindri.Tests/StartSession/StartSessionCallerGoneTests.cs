using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.StartSession;

namespace Aw.Sindri.Tests.StartSession;

/// <summary>
/// A start that passed its checks no longer follows the caller's connection (issue 7039): a phone that leaves the app cuts it. The start still has a limit of its own and ends when Sindri stops.
/// </summary>
public sealed class StartSessionCallerGoneTests : IDisposable
{
    private const string Act = "k3j9x0a1";

    private readonly StartRig _r = new();
    private readonly CancellationTokenSource _caller = new();

    public void Dispose()
    {
        _caller.Dispose();
        _r.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static StartSessionRequest Request() => new(RepoName.From("demo"), "fix the flaky test", Worktree: true, ActId.From(Act), AgentId.From("claude-code"));

    private int Recorded() => _r.Base.Store.Events.Count(e => string.Equals(e.Envelope.Type, EventTypes.AgentOp, StringComparison.Ordinal));

    [Fact, Trait("Lane", "unit")]
    public async Task A_caller_that_leaves_while_the_worktree_is_made_still_gets_one_session_and_one_event()
    {
        _r.Worktrees.BeforeMake = _caller.Cancel;
        var service = _r.Service();

        var started = await service.Handle(Request(), _caller.Token);
        var again = await service.Handle(Request(), Token);

        Assert.True(started.IsSuccess, started.IsError ? started.Error.ToString() : null);
        Assert.Equal(started.Value, again.Value);
        _ = Assert.Single(_r.Host.Started);
        _ = Assert.Single(_r.Worktrees.Live);
        Assert.Equal((1, 1), (_r.Host.LiveCount, Recorded()));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_caller_that_leaves_while_tmux_starts_still_gets_one_session_and_one_event()
    {
        _r.Host.Starting = _ => _caller.Cancel();

        var started = await _r.Service().Handle(Request(), _caller.Token);

        Assert.True(started.IsSuccess, started.IsError ? started.Error.ToString() : null);
        Assert.Equal((1, 1), (_r.Host.LiveCount, Recorded()));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_start_that_overruns_the_services_own_limit_is_SND_AGENT_014_and_leaves_nothing_and_the_actId_stays_free()
    {
        _r.Worktrees.BeforeMake = () => _r.Base.Clock.Advance(TimeSpan.FromMinutes(36));
        var service = _r.Service();

        var failed = await service.Handle(Request(), Token);
        _r.Worktrees.BeforeMake = null;
        var retried = await service.Handle(Request(), Token);

        Assert.True(failed.IsError);
        Assert.Equal(SindriErrors.AgentStartFailed.Code, failed.Error.Code);
        Assert.True(retried.IsSuccess, retried.IsError ? retried.Error.ToString() : null);
        _ = Assert.Single(_r.Worktrees.Live);
        Assert.Equal((1, 1), (_r.Host.LiveCount, Recorded()));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Sindri_stopping_while_tmux_starts_ends_the_half_made_session_and_records_nothing()
    {
        _r.Host.Starting = _ => _r.Shutdown.Request();

        var failed = await _r.Service().Handle(Request(), Token);

        Assert.True(failed.IsError);
        Assert.Equal(SindriErrors.AgentStartFailed.Code, failed.Error.Code);
        Assert.Contains("stopping", failed.Error.Message, StringComparison.Ordinal);
        Assert.Equal((0, 0), (_r.Host.LiveCount, Recorded()));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_replay_after_a_restart_makes_nothing_while_the_recorded_session_lives()
    {
        var first = await _r.Service().Handle(Request(), Token);

        var replay = await _r.Restarted().Handle(Request(), Token);

        Assert.True(replay.IsSuccess, replay.IsError ? replay.Error.ToString() : null);
        Assert.Equal(first.Value, replay.Value);
        _ = Assert.Single(_r.Worktrees.Names);
        Assert.Equal((1, 1), (_r.Host.LiveCount, Recorded()));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_caller_while_the_first_start_runs_waits_and_gets_the_same_answer()
    {
        var service = _r.Service();
        Task<Kernel.Result<StartedSession>>? second = null;
        _r.Worktrees.BeforeMake = () => second ??= service.Handle(Request(), Token).AsTask();

        var first = await service.Handle(Request(), _caller.Token);
        var again = await second!;

        Assert.True(first.IsSuccess, first.IsError ? first.Error.ToString() : null);
        Assert.Equal(first.Value, again.Value);
        _ = Assert.Single(_r.Host.Started);
        Assert.Equal((1, 1), (_r.Host.LiveCount, Recorded()));
    }
}
