using Aw.Kernel.Testing;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>An applied sweep that names its worktrees removes no other one, over a real git repo.</summary>
[Lane(TestLane.Integration)]
public sealed class WorktreeSweepIdsTests
{
    [Fact]
    public async Task Sweep_apply_with_ids_removes_only_the_named_worktrees()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var first = (await rig.Create(human, "feat/first")).Value;
        var second = (await rig.Create(human, "feat/second")).Value;
        await WorktreeRig.Commit(first.Path);
        await WorktreeRig.Commit(second.Path);
        _ = await rig.Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "merge", "-q", "--no-ff", "-m", "merge first", "feat/first");
        _ = await rig.Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "merge", "-q", "--no-ff", "-m", "merge second", "feat/second");

        var sweep = await rig.Sweep(human, apply: true, ids: [first.WorktreeId!.Value.Value]);

        Assert.Equal(first.WorktreeId, Assert.Single(sweep.Value.Reclaimed).WorktreeId);
        Assert.False(Directory.Exists(first.Path));
        Assert.True(Directory.Exists(second.Path));
    }
}
