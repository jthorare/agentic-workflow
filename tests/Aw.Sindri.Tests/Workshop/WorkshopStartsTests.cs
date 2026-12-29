using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;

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

        Assert.Equal(SindriErrors.WorkshopNotApproved.Code, (await rig.Start(runner, rig.Repo.Path)).Error.Code);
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

        Assert.Equal(SindriErrors.WorkshopNotApproved.Code, (await rig.Start(runner, rig.Repo.Path)).Error.Code);
        Assert.Null(runner.Started);
    }

    [Theory]
    [InlineData("other", "/work/demo", null)]
    [InlineData("demo", "/work/other", null)]
    [InlineData("demo", "/work/demo", "abc")]
    public void An_approval_of_another_repo_folder_or_list_of_steps_does_not_count(string repo, string root, string? hash)
    {
        var plan = WorkshopPlan.Create([RunnerRig.Server()]).Value;
        var target = new WorkshopTarget("demo", "/work/demo", "/work/demo");

        Assert.True(ApprovedWorkshop.Of(target, plan, Approval("demo", "/work/demo", plan.Hash)).IsSuccess);
        Assert.Equal(SindriErrors.WorkshopNotApproved.Code, ApprovedWorkshop.Of(target, plan, Approval(repo, root, hash ?? plan.Hash)).Error.Code);
    }

    private static WorkshopApproval Approval(string repo, string root, string hash) => new(repo, root, hash, DateTimeOffset.UnixEpoch, "human:cli");

    private sealed class SeenRunner : IWorkshopRunner
    {
        internal ApprovedWorkshop? Started { get; private set; }

        public Result<WorkshopRun> Start(ApprovedWorkshop approved)
        {
            Started = approved;
            return new WorkshopRun(WorkshopRunId.From(new string('a', 32)), approved.Target.Repo, approved.Target.Worktree, WorkshopRunState.Starting, Detail: null, Url: null, DateTimeOffset.UnixEpoch, EndedAt: null, []);
        }

        public IReadOnlyList<WorkshopRun> List() => [];

        public ValueTask<Result<WorkshopRun>> Stop(WorkshopRunId id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask StopAll(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<int> Recover(CancellationToken cancellationToken) => ValueTask.FromResult(0);
    }
}
