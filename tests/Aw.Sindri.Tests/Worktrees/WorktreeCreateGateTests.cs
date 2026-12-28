using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// A create in three steps (issue 5975): it claims its folder under the command gate, lets git make the tree outside the gate and writes the record under the gate again. While git works, every
/// other command gets the gate and only that folder is busy. The claim lives in memory and goes when the create ends, however it ends, so nothing on disk can block a later create.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class WorktreeCreateGateTests
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(10);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // holds every 'git worktree add' of 'branch' where git would start, until the test lets it go
    private static HeldGit HoldGit(WorktreeRig rig, string branch, Error? fail = null)
    {
        var git = new HeldGit(branch, fail);
        rig.Decorate = inner => new HeldWorktrees(inner, git);
        return git;
    }

    [Fact]
    public async Task While_git_makes_a_tree_the_gate_is_free_and_nothing_is_on_disk_that_outlives_the_process()
    {
        using var rig = await WorktreeRig.Create();
        var git = HoldGit(rig, "feat/slow");

        var making = rig.Create(WorktreeRig.Human(), "feat/slow").AsTask();
        await git.Reached.Task.WaitAsync(_patience, TimeProvider.System, Token);

        using (var held = await rig.Gate.Enter(Token))
        {
            Assert.NotNull(held);   // any other command gets the gate at once
        }

        Assert.Empty(await rig.Tracked());   // a serve that dies here leaves no record and no claim: the next start makes the tree as if nobody had asked

        git.Go.SetResult();
        var made = await making.WaitAsync(_patience, TimeProvider.System, Token);
        Assert.True(made.IsSuccess);
        Assert.True(Directory.Exists(made.Value.Path));
        _ = Assert.Single(await rig.Tracked());
    }

    [Fact]
    public async Task Two_creates_of_one_branch_make_one_tree_and_one_record()
    {
        using var rig = await WorktreeRig.Create();
        var git = HoldGit(rig, "feat/twice");

        var first = rig.Create(WorktreeRig.Human(), "feat/twice").AsTask();
        await git.Reached.Task.WaitAsync(_patience, TimeProvider.System, Token);
        var second = rig.Create(WorktreeRig.Human(), "feat/twice").AsTask();
        git.Go.SetResult();
        var one = await first.WaitAsync(_patience, TimeProvider.System, Token);
        var two = await second.WaitAsync(_patience, TimeProvider.System, Token);

        Assert.True(one.IsSuccess);
        Assert.True(two.IsSuccess);
        Assert.Equal(one.Value.WorktreeId, two.Value.WorktreeId);
        Assert.Equal(1, git.Calls);   // the second waited for the first and got its tree
        Assert.Equal("feat/twice", Assert.Single(await rig.Tracked()).Branch);
    }

    // why: a git that is killed in its checkout leaves a locked tree with an empty index, and the next create of the branch would hand that out as good
    [Fact]
    public async Task A_caller_that_leaves_while_git_makes_the_tree_does_not_end_git_and_the_tree_is_tracked()
    {
        using var rig = await WorktreeRig.Create();
        var git = HoldGit(rig, "feat/left");
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var first = rig.Create(WorktreeRig.Human(), "feat/left", caller.Token).AsTask();
        await git.Reached.Task.WaitAsync(_patience, TimeProvider.System, Token);
        var second = rig.Create(WorktreeRig.Human(), "feat/left").AsTask();
        await caller.CancelAsync();
        git.Go.SetResult();
        var one = await first.WaitAsync(_patience, TimeProvider.System, Token);
        var two = await second.WaitAsync(_patience, TimeProvider.System, Token);

        Assert.True(one.IsSuccess);   // git went on to its end, and so did the record
        Assert.False(git.Ended);
        Assert.True(two.IsSuccess);
        Assert.Equal(one.Value.WorktreeId, two.Value.WorktreeId);
        Assert.Equal(1, git.Calls);
        Assert.Equal("feat/left", Assert.Single(await rig.Tracked()).Branch);
    }

    [Fact]
    public async Task A_remove_of_a_tree_git_is_making_again_is_refused()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/back")).Value;
        Directory.Delete(tree.Path, recursive: true);
        _ = await rig.Repo.Git("worktree", "prune");
        var git = HoldGit(rig, "feat/back");

        var making = rig.Create(WorktreeRig.Human(), "feat/back").AsTask();
        await git.Reached.Task.WaitAsync(_patience, TimeProvider.System, Token);
        var removed = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value).AsTask().WaitAsync(_patience, TimeProvider.System, Token);

        Assert.Equal(SindriErrors.WorktreeInUse.Code, removed.Error.Code);
        Assert.Contains("is being created since", removed.Error.Message, StringComparison.Ordinal);
        git.Go.SetResult();
        Assert.True((await making.WaitAsync(_patience, TimeProvider.System, Token)).IsSuccess);
        Assert.True(Directory.Exists(tree.Path));
        _ = Assert.Single(await rig.Tracked());
    }

    [Fact]
    public async Task A_create_that_fails_in_git_leaves_no_record_and_no_claim()
    {
        using var rig = await WorktreeRig.Create();
        var git = HoldGit(rig, "feat/broken", SindriErrors.WorktreeGitFailed.With("git said no"));
        git.Go.SetResult();

        var failed = await rig.Create(WorktreeRig.Human(), "feat/broken");

        Assert.Equal(SindriErrors.WorktreeGitFailed.Code, failed.Error.Code);
        Assert.Empty(await rig.Tracked());
        rig.Decorate = null;
        var again = await rig.Create(WorktreeRig.Human(), "feat/broken").AsTask().WaitAsync(_patience, TimeProvider.System, Token);   // a claim left behind would keep this one waiting
        Assert.True(again.IsSuccess);
        Assert.True((await rig.Remove(WorktreeRig.Human(), again.Value.WorktreeId!.Value.Value).AsTask().WaitAsync(_patience, TimeProvider.System, Token)).IsSuccess);
    }

    [Fact]
    public async Task A_create_in_flight_counts_against_the_session_quota()
    {
        using var rig = await WorktreeRig.Create();
        var session = WorktreeRig.Session();
        Assert.True((await rig.Create(session, "feat/one")).IsSuccess);
        Assert.True((await rig.Create(session, "feat/two")).IsSuccess);
        var git = HoldGit(rig, "feat/three");

        var third = rig.Create(session, "feat/three").AsTask();
        await git.Reached.Task.WaitAsync(_patience, TimeProvider.System, Token);
        var fourth = await rig.Create(session, "feat/four").AsTask().WaitAsync(_patience, TimeProvider.System, Token);

        Assert.Equal(SindriErrors.WorktreeQuota.Code, fourth.Error.Code);   // two trees and one being made are the session's three
        git.Go.SetResult();
        Assert.True((await third.WaitAsync(_patience, TimeProvider.System, Token)).IsSuccess);
    }

    // why (issue 6016): 'sindri stop' killed the running git, and the next create of the branch handed the half-made tree out
    [Fact]
    public async Task Stop_lets_a_worktree_create_finish()
    {
        using var rig = await WorktreeRig.Create();
        var git = HoldGit(rig, "feat/stopped");

        var making = rig.Create(WorktreeRig.Human(), "feat/stopped").AsTask();
        await git.Reached.Task.WaitAsync(_patience, TimeProvider.System, Token);
        rig.GateLock.Stop();
        var answered = await making.WaitAsync(_patience, TimeProvider.System, Token);   // the caller is answered while git still runs

        Assert.Equal(SindriErrors.CommandBusy.Code, answered.Error.Code);
        await NextStartGets(rig, git, "feat/stopped");
    }

    [Fact]
    public async Task Stop_lets_the_checkout_of_a_switched_tree_finish()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/x")).Value;
        _ = await TempGitRepo.GitOut(tree.Path, "switch", "-q", "-c", "feat-x");
        var git = HoldGit(rig, "feat-x");

        var making = rig.Create(WorktreeRig.Human(), "feat-x").AsTask();
        await git.Reached.Task.WaitAsync(_patience, TimeProvider.System, Token);
        rig.GateLock.Stop();
        var answered = await making.WaitAsync(_patience, TimeProvider.System, Token);

        Assert.Equal(SindriErrors.CommandBusy.Code, answered.Error.Code);
        await NextStartGets(rig, git, "feat-x");
    }

    [Fact]
    public async Task Stop_lets_the_switch_of_a_reused_tree_finish()
    {
        using var rig = await WorktreeRig.Create();
        Assert.True((await rig.Create(WorktreeRig.Human(), "feat/idle")).IsSuccess);
        var git = HoldGit(rig, "feat/next");

        var making = rig.Create(WorktreeRig.Human(), "feat/next", reuseClean: true).AsTask();
        await git.Reached.Task.WaitAsync(_patience, TimeProvider.System, Token);
        rig.GateLock.Stop();
        var answered = await making.WaitAsync(_patience, TimeProvider.System, Token);

        Assert.Equal(SindriErrors.CommandBusy.Code, answered.Error.Code);
        git.Go.SetResult();
        await git.Finished.Task.WaitAsync(_patience, TimeProvider.System, Token);
        Assert.False(git.Ended);
    }

    // git goes on to its end, and a create after the next start gets the whole tree
    private static async Task NextStartGets(WorktreeRig rig, HeldGit git, string branch)
    {
        git.Go.SetResult();
        await git.Finished.Task.WaitAsync(_patience, TimeProvider.System, Token);
        Assert.False(git.Ended);
        rig.Decorate = null;
        using var gate = new Features.Commands.CommandGateLock();
        rig.Gate = new Features.Commands.CommandGateAccess(gate, TimeProvider.System);

        var next = await rig.Create(WorktreeRig.Human(), branch).AsTask().WaitAsync(_patience, TimeProvider.System, Token);

        Assert.True(next.IsSuccess);
        Assert.Equal(branch, Assert.Single(await rig.Tracked()).Branch);
    }

    private sealed class HeldGit(string branch, Error? fail)
    {
        private int _calls;

        public string Branch { get; } = branch;

        public Error? Fail { get; } = fail;

        public int Calls => Volatile.Read(ref _calls);

        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Go { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Set when the held git has run to its end.</summary>
        public TaskCompletionSource Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>True when the token git was given had ended by the time the test let git go: the real git would have been killed.</summary>
        public bool Ended { get; set; }

        public void Count() => _ = Interlocked.Increment(ref _calls);
    }

    // the real strategy, with the test's hold in front of the make
    private sealed class HeldWorktrees(ILaunchWorktrees inner, HeldGit git) : ILaunchWorktrees
    {
        public ValueTask<string> Strategy(CancellationToken cancellationToken) => inner.Strategy(cancellationToken);

        public async ValueTask<Result<WorktreeCheckout>> Ensure(WorktreeRequest request, CancellationToken cancellationToken)
        {
            if (!string.Equals(request.Branch, git.Branch, StringComparison.Ordinal))
            {
                return await inner.Ensure(request, cancellationToken);
            }

            await Hold(cancellationToken);
            if (git.Fail is { } error)
            {
                return error;
            }

            var made = await inner.Ensure(request, cancellationToken);
            _ = git.Finished.TrySetResult();
            return made;
        }

        private async Task Hold(CancellationToken cancellationToken)
        {
            git.Count();
            _ = git.Reached.TrySetResult();
            await git.Go.Task;
            git.Ended = cancellationToken.IsCancellationRequested;
            cancellationToken.ThrowIfCancellationRequested();
        }

        public ValueTask<Result<string>> BaseOf(string repoRoot, string reference, CancellationToken cancellationToken) => inner.BaseOf(repoRoot, reference, cancellationToken);

        public ValueTask<Result<Unit>> Remove(string path, CancellationToken cancellationToken) => inner.Remove(path, cancellationToken);

        public ValueTask<Result<Unit>> Remove(string path, bool allowUnpushed, CancellationToken cancellationToken) => inner.Remove(path, allowUnpushed, cancellationToken);

        public ValueTask<Result<string>> Root(string repoRoot, CancellationToken cancellationToken) => inner.Root(repoRoot, cancellationToken);

        public async ValueTask<Result<Unit>> Reuse(string path, string branch, string baseCommit, CancellationToken cancellationToken)
        {
            if (!string.Equals(branch, git.Branch, StringComparison.Ordinal))
            {
                return await inner.Reuse(path, branch, baseCommit, cancellationToken);
            }

            await Hold(cancellationToken);
            var switched = await inner.Reuse(path, branch, baseCommit, cancellationToken);
            _ = git.Finished.TrySetResult();
            return switched;
        }
    }
}
