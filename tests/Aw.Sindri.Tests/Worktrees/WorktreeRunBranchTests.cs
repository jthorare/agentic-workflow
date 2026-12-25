using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>'worktree create' leaves a workflow run's branch and tree to the run (issue 6354).</summary>
public sealed class WorktreeRunBranchTests
{
    [Fact, Trait("Lane", "integration")]
    public async Task A_workflow_runs_branch_is_refused_and_nothing_is_made()
    {
        using var rig = await WorktreeRig.Create();

        var view = await rig.Create(WorktreeRig.Human(), "wf/demo/1-1-build/work");

        Assert.True(view.IsError);
        Assert.Equal(SindriErrors.WorktreeInvalid.Code, view.Error.Code);
        Assert.Contains("workflow run's branch", view.Error.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(rig.Root, "wf-demo-1-1-build-work")));
        Assert.Empty(await rig.Tracked());
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData(51, 99)]
    [InlineData(52, 100)]
    public async Task A_steps_tree_with_a_long_folder_name_is_not_taken_over(int stepLength, int folderLength)
    {
        using var rig = await WorktreeRig.Create();
        var workflow = new string('a', 40);
        var step = new string('b', stepLength);
        var folder = $"wf-{workflow}-1-1-{step}";
        var branch = $"wf/{workflow}/1-1-{step}/work";
        Assert.Equal(folderLength, folder.Length);
        Assert.NotEqual(folder, WorktreeNames.Slug(branch), StringComparer.Ordinal);   // the cut keeps the two names apart
        var path = Path.Combine(rig.Root, folder);
        _ = await rig.Repo.Git("worktree", "add", "-q", "-b", branch, path);   // as a run makes it: at main's head, in no record

        var view = await rig.Create(WorktreeRig.Human(), branch);

        Assert.True(view.IsError);
        Assert.Equal(SindriErrors.WorktreeInvalid.Code, view.Error.Code);
        Assert.Empty(await rig.Tracked());
        Assert.True(Directory.Exists(path));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_folder_that_holds_another_branch_is_refused_and_stays_that_branchs()
    {
        using var rig = await WorktreeRig.Create();
        var first = (await rig.Create(WorktreeRig.Human(), "feat/a")).Value;

        var second = await rig.Create(WorktreeRig.Human(), "feat-a");   // both names make the folder 'feat-a'

        Assert.True(second.IsError);
        Assert.Equal(SindriErrors.WorktreeConflict.Code, second.Error.Code);
        Assert.Equal("feat/a", (await rig.Repo.Git("-C", first.Path, "branch", "--show-current")).Trim());
        Assert.Equal("feat/a", Assert.Single(await rig.Tracked()).Branch);
    }
}
