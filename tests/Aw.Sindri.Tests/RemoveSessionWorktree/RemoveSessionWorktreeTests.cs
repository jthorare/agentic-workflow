using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.RemoveSessionWorktree;
using Aw.Sindri.Features.StartSession;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Tests.StartSession;

namespace Aw.Sindri.Tests.RemoveSessionWorktree;

/// <summary>
/// RemoveSessionWorktree (agents spec §15.8, A7): 'git worktree remove' without --force on the path the start recorded in its agent.op event.
/// A tree with changes, or one no start made, is SND-AGENT-018.
/// </summary>
public sealed class RemoveSessionWorktreeTests : IDisposable
{
    private const string Act = "k3j9x0a1";

    private readonly StartRig _r = new();

    public void Dispose() => _r.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<StartedSession> Started(bool worktree = true, bool ended = true)
    {
        var started = (await _r.Service().Handle(new StartSessionRequest(RepoName.From("demo"), AgentId.From("claude-code"), "hi", worktree, ActId.From(Act)), Token)).Value;
        if (ended)
        {
            _r.Host.End("sindri-" + Act);   // why: a worktree is removed only once its session has Ended (#3466)
        }

        return started;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Remove_while_the_session_still_runs_is_SND_AGENT_018_and_keeps_the_tree()
    {
        _ = await Started(ended: false);

        var kept = await _r.RemoveService().Handle(new RemoveSessionWorktreeRequest(ActId.From(Act)), Token);

        Assert.True(kept.IsError);
        Assert.Equal(SindriErrors.AgentWorktreeKept.Code, kept.Error.Code);
        Assert.Contains("still running", kept.Error.Message, StringComparison.Ordinal);
        _ = Assert.Single(_r.Worktrees.Live);
        Assert.Empty(_r.Worktrees.Removed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Remove_when_tmux_cannot_be_asked_is_SND_AGENT_018_that_says_so_and_keeps_the_tree()
    {
        _ = await Started();
        _r.Host.PaneLookupFails = true;

        var kept = await _r.RemoveService().Handle(new RemoveSessionWorktreeRequest(ActId.From(Act)), Token);

        Assert.Equal(SindriErrors.AgentWorktreeKept.Code, kept.Error.Code);
        Assert.Contains("can't tell", kept.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("session still running", kept.Error.Message, StringComparison.Ordinal);   // why: not the "end it first" message; the cannot-tell one says "is still running:" too
        _ = Assert.Single(_r.Worktrees.Live);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Remove_takes_a_clean_worktree_of_a_started_session_and_answers_its_path()
    {
        _ = await Started();

        var removed = await _r.RemoveService().Handle(new RemoveSessionWorktreeRequest(ActId.From(Act)), Token);

        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.ToString() : null);
        Assert.Equal(Act, removed.Value.ActId.Value);
        Assert.Equal(_r.Worktrees.Removed, [removed.Value.Path]);
        Assert.Empty(_r.Worktrees.Live);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Remove_of_a_tree_with_changes_is_SND_AGENT_018_with_the_status_summary_and_keeps_the_tree()
    {
        _ = await Started();
        _r.Worktrees.Status = " M src/Checkout.cs";

        var kept = await _r.RemoveService().Handle(new RemoveSessionWorktreeRequest(ActId.From(Act)), Token);

        Assert.True(kept.IsError);
        Assert.Equal(SindriErrors.AgentWorktreeKept.Code, kept.Error.Code);
        Assert.Contains("M src/Checkout.cs", kept.Error.Message, StringComparison.Ordinal);
        _ = Assert.Single(_r.Worktrees.Live);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Remove_of_a_tree_with_changes_keeps_the_further_lines_of_the_refusal()
    {
        _ = await Started();
        _r.Worktrees.Status = " M src/Checkout.cs";
        _r.Worktrees.RefusalMore = "\na merge is under way in it";

        var kept = await _r.RemoveService().Handle(new RemoveSessionWorktreeRequest(ActId.From(Act)), Token);

        Assert.Contains("M src/Checkout.cs", kept.Error.Message, StringComparison.Ordinal);
        Assert.Contains("a merge is under way", kept.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Remove_of_an_actId_no_start_recorded_is_SND_AGENT_018_and_removes_nothing()
    {
        var kept = await _r.RemoveService().Handle(new RemoveSessionWorktreeRequest(ActId.From("never0000")), Token);

        Assert.True(kept.IsError);
        Assert.Equal(SindriErrors.AgentWorktreeKept.Code, kept.Error.Code);
        Assert.Empty(_r.Worktrees.Removed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Remove_of_a_start_that_made_no_worktree_is_SND_AGENT_018()
    {
        _ = await Started(worktree: false);

        var kept = await _r.RemoveService().Handle(new RemoveSessionWorktreeRequest(ActId.From(Act)), Token);

        Assert.True(kept.IsError);
        Assert.Equal(SindriErrors.AgentWorktreeKept.Code, kept.Error.Code);
        Assert.Empty(_r.Worktrees.Removed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Remove_goes_on_when_its_caller_leaves_while_git_deletes_the_tree()
    {
        _ = await Started();
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _r.Worktrees.BeforeRemove = async git =>
        {
            await caller.CancelAsync();
            Assert.False(git.IsCancellationRequested, "a git that is killed while it deletes leaves a folder without '.git' (issue 5497)");
        };

        var removed = await _r.RemoveService().Handle(new RemoveSessionWorktreeRequest(ActId.From(Act)), caller.Token);

        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.ToString() : null);
        Assert.Empty(_r.Worktrees.Live);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stop_while_git_deletes_the_tree_answers_the_caller_and_leaves_git_to_its_end()
    {
        _ = await Started();
        using var stopping = new CancellationTokenSource();
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _r.Worktrees.BeforeRemove = async git =>
        {
            await stopping.CancelAsync();   // 'sindri stop' as git deletes
            await go.Task.WaitAsync(git);
        };
        var service = new RemoveSessionWorktreeService(_r.Book, _r.Worktrees, _r.Base.Callers, _r.Host, new StoppingGate(stopping.Token), _r.Removals);

        var answered = await service.Handle(new RemoveSessionWorktreeRequest(ActId.From(Act)), Token);

        Assert.True(answered.IsError);
        Assert.Equal(SindriErrors.CommandBusy.Code, answered.Error.Code);
        Assert.Contains("the process is stopping", answered.Error.Message, StringComparison.Ordinal);
        _ = go.TrySetResult();
    }

    private sealed class StoppingGate(CancellationToken stopping) : ICommandGate
    {
        public CancellationToken Stopping => stopping;

        public ValueTask<IDisposable?> Enter(CancellationToken cancellationToken) => ValueTask.FromResult<IDisposable?>(null);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_remove_while_git_deletes_the_tree_is_SND_AGENT_018_and_the_next_one_is_not_blocked()
    {
        _ = await Started();
        Result<RemovedWorktree>? second = null;
        _r.Worktrees.BeforeRemove = async _ =>
        {
            _r.Worktrees.BeforeRemove = null;
            second = await _r.RemoveService().Handle(new RemoveSessionWorktreeRequest(ActId.From(Act)), Token);
        };

        var first = await _r.RemoveService().Handle(new RemoveSessionWorktreeRequest(ActId.From(Act)), Token);

        Assert.True(first.IsSuccess, first.IsError ? first.Error.ToString() : null);
        Assert.NotNull(second);
        Assert.True(second.IsError, "two removes of one tree ran at once");
        Assert.Equal(SindriErrors.AgentWorktreeKept.Code, second.Error.Code);
        Assert.Contains("is being removed since", second.Error.Message, StringComparison.Ordinal);
        Assert.True((await _r.RemoveService().Handle(new RemoveSessionWorktreeRequest(ActId.From(Act)), Token)).IsSuccess, "the mark of a remove that ended must not block the next one");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Remove_finds_the_path_in_the_ledger_after_a_restart()
    {
        _ = await Started();
        var afterRestart = new StartedSessions(_r.Base.Store, _r.Base.Events);   // a new process: nothing in memory

        var removed = await new RemoveSessionWorktreeService(afterRestart, _r.Worktrees, _r.Base.Callers, _r.Host, new OpenGate(), _r.Removals).Handle(new RemoveSessionWorktreeRequest(ActId.From(Act)), Token);

        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.ToString() : null);
        _ = Assert.Single(_r.Worktrees.Removed);
    }
}
