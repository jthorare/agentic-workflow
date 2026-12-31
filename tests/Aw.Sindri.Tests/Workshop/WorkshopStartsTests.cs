using Aw.Kernel.Testing;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Workshop.Core;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Issue 7047: a person approves the steps before they run, and exactly those steps run.</summary>
[Lane(TestLane.Integration)]
public sealed class WorkshopStartsTests
{
    [Fact]
    public async Task Steps_that_no_person_approved_do_not_start()
    {
        using var rig = await WorkshopRig.Create();
        var runner = new SeenRunner();

        Assert.Equal(WorkshopErrors.WorkshopNotApproved.Code, (await rig.Start(runner, rig.Repo.Path)).Error.Code);
        Assert.Null(runner.Started);
    }

    [Fact]
    public async Task Approved_steps_start_in_every_worktree_of_the_repo()
    {
        using var rig = await WorkshopRig.Create();
        var worktree = await rig.Worktree("second");
        var hash = (await rig.Get()).Value.Hash;
        _ = (await rig.Approve(hash)).Value;
        var runner = new SeenRunner();

        Assert.True((await rig.Start(runner, worktree)).IsSuccess);
        Assert.Equal((hash, worktree), (runner.Started?.Plan.Hash, runner.Started?.Target.Worktree));
    }

    [Fact]
    public async Task A_changed_step_needs_a_new_approval()
    {
        using var rig = await WorkshopRig.Create();
        _ = (await rig.Approve((await rig.Get()).Value.Hash)).Value;
        WorkshopRig.Write(rig.Repo.Path, WorkshopRig.File.Replace("web.py", "other.py", StringComparison.Ordinal));
        var runner = new SeenRunner();

        Assert.Equal(WorkshopErrors.WorkshopNotApproved.Code, (await rig.Start(runner, rig.Repo.Path)).Error.Code);
        Assert.Null(runner.Started);
    }

    [Fact]
    public async Task Commits_that_may_come_from_a_fork_need_a_yes_of_their_own_for_that_worktree_and_commit()
    {
        using var rig = await WorkshopRig.Create();
        var (one, two) = (await rig.Worktree("one"), await rig.Worktree("two"));
        var hash = (await rig.Get()).Value.Hash;
        _ = (await rig.Approve(hash)).Value;
        var commit = await rig.Foreign(one);
        _ = await rig.Repo.Git("-C", two, "reset", "-q", "--hard", commit);
        WorkshopRig.Write(one, WorkshopRig.File);
        WorkshopRig.Write(two, WorkshopRig.File);
        var runner = new SeenRunner();

        var asked = (await rig.Start(runner, one)).Error;
        Assert.Equal(WorkshopErrors.WorkshopNotApproved.Code, asked.Code);
        Assert.Contains("may come from a fork", asked.Message, StringComparison.Ordinal);
        Assert.Equal((commit, false), ((await rig.Get(worktree: one)).Value.Commit, (await rig.Get(worktree: one)).Value.Approved));
        Assert.Equal(WorkshopErrors.WorkshopChanged.Code, (await rig.Approve(hash, worktree: one)).Error.Code);
        Assert.Null(runner.Started);

        _ = (await rig.Approve(hash, worktree: one, commit: commit)).Value;

        Assert.True((await rig.Start(runner, one)).IsSuccess);
        Assert.Equal(WorkshopErrors.WorkshopNotApproved.Code, (await rig.Start(runner, two)).Error.Code);
        Assert.NotEqual(commit, await rig.Foreign(one), StringComparer.Ordinal);
        WorkshopRig.Write(one, WorkshopRig.File);
        Assert.Equal(WorkshopErrors.WorkshopNotApproved.Code, (await rig.Start(runner, one)).Error.Code);
    }

    [Theory]
    [InlineData("other", "/work/demo", null)]
    [InlineData("demo", "/work/other", null)]
    [InlineData("demo", "/work/demo", "abc")]
    public void An_approval_of_another_repo_folder_or_list_of_steps_does_not_count(string repo, string root, string? hash)
    {
        var plan = WorkshopPlan.Create([RunnerRig.Server()]).Value;
        var target = new WorkshopTarget("demo", "/work/demo", "/work/demo");

        var own = new WorkshopOrigin(new string('a', 40), Doubt: null);

        Assert.True(ApprovedWorkshop.Of(target, plan, own, Approval("demo", "/work/demo", plan.Hash)).IsSuccess);
        Assert.Equal(WorkshopErrors.WorkshopNotApproved.Code, ApprovedWorkshop.Of(target, plan, own, Approval(repo, root, hash ?? plan.Hash)).Error.Code);
    }

    private static WorkshopApproval Approval(string repo, string root, string hash) => new(repo, root, hash, DateTimeOffset.UnixEpoch, "human:cli");

    internal sealed class SeenRunner : IWorkshopRunner
    {
        internal ApprovedWorkshop? Started { get; private set; }

        public Result<WorkshopRun> Start(ApprovedWorkshop approved)
        {
            Started = approved;
            return new WorkshopRun(WorkshopRunId.From(new string('a', 32)), approved.Target.Repo, approved.Target.Worktree, WorkshopRunState.Starting, Detail: null, Url: null, DateTimeOffset.UnixEpoch, EndedAt: null, []);
        }

        internal List<string> Calls { get; } = [];

        public IReadOnlyList<WorkshopRun> List() => [];

        public ValueTask<Result<WorkshopRun>> Stop(WorkshopRunId id, CancellationToken cancellationToken)
        {
            Calls.Add("stop");
            return ValueTask.FromResult<Result<WorkshopRun>>(WorkshopErrors.WorkshopRunUnknown.With("no such run"));
        }

        public ValueTask StopAll(CancellationToken cancellationToken)
        {
            Calls.Add("stop all");
            return ValueTask.CompletedTask;
        }

        public ValueTask<int> Recover(CancellationToken cancellationToken)
        {
            Calls.Add("recover");
            return ValueTask.FromResult(0);
        }
    }
}
