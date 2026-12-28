using Aw.CodeIndex.Core.Values;
using Aw.Sindri.Features.CodeIndexJobs;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.CodeIndexJobs;

/// <summary>
/// The build job's commit (#5896): one costly job runs at a time, so a build can wait an hour for its turn while merges land. It indexes main's tip of the moment its turn comes,
/// so those merges cost one build and not one build each. The tests count the builds the index was asked for and read which commit each one named.
/// </summary>
public sealed class BuildCodeIndexTipTests
{
    private static readonly CommitSha _newest = CommitSha.From(new string('3', 40));
    private readonly CodeIndexJobsRig _rig = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The job's work as the runner calls it once the build has its turn. The scripted index answers every build 'not built', which ends the job after the one call these tests read.
    private async Task Build(CommitSha asked)
    {
        await _rig.Approve(Ct);
        var events = new CodeIndexEventSource(_rig.Harness.Held, _rig.Harness.Store, _rig.Harness.Events);
        var service = new BuildCodeIndexService(_rig.Scopes, _rig.Index, events, new FakeJobContextAccessor(), _rig.Heads);
        using var caller = _rig.Harness.Callers.EnterService("code-index-main-move");
        _ = await service.Handle(new BuildCodeIndexRequest("demo", asked.Value), Ct);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Two_merges_that_landed_while_the_build_waited_are_indexed_by_that_one_build_at_the_tip()
    {
        _ = _rig.Heads.With(CodeIndexJobsRig.Demo, CodeIndexJobsRig.New, onDefaultBranch: true);
        _ = _rig.Heads.With(CodeIndexJobsRig.Demo, _newest, onDefaultBranch: true);

        await Build(CodeIndexJobsRig.Old);

        Assert.Equal((CodeIndexJobsRig.Demo, _newest), Assert.Single(_rig.Index.Builds));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_checkout_on_a_feature_branch_is_indexed_at_the_default_branchs_tip()
    {
        _ = _rig.Heads.With(CodeIndexJobsRig.Demo, CodeIndexJobsRig.Old, onDefaultBranch: false, defaultTip: _newest);

        await Build(CodeIndexJobsRig.New);

        Assert.Equal((CodeIndexJobsRig.Demo, _newest), Assert.Single(_rig.Index.Builds));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_build_whose_commit_is_still_the_tip_indexes_it()
    {
        _ = _rig.Heads.With(CodeIndexJobsRig.Demo, CodeIndexJobsRig.New, onDefaultBranch: true);

        await Build(CodeIndexJobsRig.New);

        Assert.Equal((CodeIndexJobsRig.Demo, CodeIndexJobsRig.New), Assert.Single(_rig.Index.Builds));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_tip_git_cannot_read_leaves_the_build_at_the_commit_it_was_started_with()
    {
        _ = _rig.Heads.With(CodeIndexJobsRig.Demo, head: null, onDefaultBranch: false);

        await Build(CodeIndexJobsRig.New);

        Assert.Equal((CodeIndexJobsRig.Demo, CodeIndexJobsRig.New), Assert.Single(_rig.Index.Builds));
    }
}
