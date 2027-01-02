using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>'sindri worktree sweep' also goes over '.claude/worktrees' (issue 7651): it said 0 while 424 trees were there.</summary>
[Lane(TestLane.Integration)]
public sealed class WorktreeSweepLocalTests
{
    private const string Gone = "/repos/demo/.claude/worktrees/wf-a-1-1-build";
    private const string Held = "/repos/demo/.claude/worktrees/wf-a-1-2-build";

    private static Result<LocalWorktreeSweep> Found => new LocalWorktreeSweep(
        [new WorktreeView(WorktreeId: null, Gone, "demo", "wf/a/1-1-build/work", "git_worktree", Reclaimable: true, Tracked: false, Dirty: false, Merged: false, Missing: false, "workflow:a@1:1")],
        new Dictionary<string, string>(StringComparer.Ordinal) { [Held] = "its pull request acme/api#7 is open" },
        [Held]);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_persons_sweep_names_the_trees_launches_made(bool apply)
    {
        using var rig = await WorktreeRig.Create();
        var local = new FixedLocalWorktrees(Found);
        rig.Local = local;

        var swept = (await rig.Sweep(WorktreeRig.Human(), apply)).Value;

        Assert.Equal([(null, apply)], local.Asked);
        Assert.Equal(Gone, Assert.Single(swept.Reclaimed).Path);
        var kept = Assert.Single(swept.Skipped);
        Assert.Equal((Held, SindriErrors.WorktreeInUse.Code), (kept.WorktreeId, kept.Code));
        Assert.Equal([Held], swept.Cleared);
    }

    [Fact]
    public async Task A_sessions_sweep_leaves_them_alone()
    {
        using var rig = await WorktreeRig.Create();
        var local = new FixedLocalWorktrees(Found);
        rig.Local = local;

        Assert.Empty((await rig.Sweep(WorktreeRig.Session(), apply: true)).Value.Reclaimed);
        Assert.Empty(local.Asked);
    }

    [Fact]
    public async Task A_look_that_failed_is_named_and_does_not_hide_what_the_sweep_removed()
    {
        using var rig = await WorktreeRig.Create();
        rig.Local = new FixedLocalWorktrees(SindriErrors.ApiTimeout.With("the views are busy"));

        var kept = Assert.Single((await rig.Sweep(WorktreeRig.Human(), apply: true)).Value.Skipped);

        Assert.Equal((".claude/worktrees", SindriErrors.ApiTimeout.Code), (kept.WorktreeId, kept.Code));
    }
}
