using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Infrastructure.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>A repo whose config says 'status.showUntrackedFiles=no' hides untracked files from a plain 'git status' and from git's own check before 'git worktree remove'. Neither may delete them.</summary>
[Lane(TestLane.Integration)]
public sealed class WorktreeHiddenUntrackedTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Remove_keeps_a_tree_with_an_untracked_file_the_config_hides()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/hidden")).Value;
        var note = await Hide(rig, tree.Path);

        var removed = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value);

        Assert.True(File.Exists(note), "the untracked file is gone");
        Assert.Equal(SindriErrors.WorktreeDirty.Code, removed.Error.Code);
        Assert.Contains("unsaved.txt", removed.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sweep_keeps_a_tree_with_an_untracked_file_the_config_hides()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/hidden")).Value;
        rig.PrStates[tree.Path] = "merged";
        var note = await Hide(rig, tree.Path);

        _ = await rig.Sweep(WorktreeRig.Human(), apply: true);

        Assert.True(File.Exists(note), "the untracked file is gone");
    }

    [Fact]
    public async Task The_one_off_status_summary_names_an_untracked_file_the_config_hides()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/hidden")).Value;
        _ = await Hide(rig, tree.Path);

        var summary = await new OneOffWorktrees(new GitWorktrees(), static _ => null).StatusSummary(tree.Path, Token);

        Assert.Contains("unsaved.txt", summary, StringComparison.Ordinal);
    }

    private static async Task<string> Hide(WorktreeRig rig, string tree)
    {
        _ = await rig.Repo.Git("config", "status.showUntrackedFiles", "no");
        var note = Path.Combine(tree, "unsaved.txt");
        await File.WriteAllTextAsync(note, "work nobody saved", Token);
        return note;
    }
}
