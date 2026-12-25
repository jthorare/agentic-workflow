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

    [Fact, Trait("Lane", "integration")]
    public async Task A_steps_tree_whose_folder_is_100_characters_is_not_taken_over()
    {
        using var rig = await WorktreeRig.Create();
        var workflow = new string('a', 40);
        var step = new string('b', 52);
        var folder = $"wf-{workflow}-1-1-{step}";
        var branch = $"wf/{workflow}/1-1-{step}/work";
        Assert.Equal(folder, WorktreeNames.Slug(branch));   // the cut at 100 characters drops "-work", so both names are one
        var path = Path.Combine(rig.Root, folder);
        _ = await rig.Repo.Git("worktree", "add", "-q", "-b", branch, path);   // as a run makes it: at main's head, in no record

        var view = await rig.Create(WorktreeRig.Human(), branch);

        Assert.True(view.IsError);
        Assert.Equal(SindriErrors.WorktreeInvalid.Code, view.Error.Code);
        Assert.Empty(await rig.Tracked());
        Assert.True(Directory.Exists(path));
    }
}
