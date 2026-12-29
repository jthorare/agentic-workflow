using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>A tracked worktree whose repo is no longer in the profile (issue 7027): the read by the repo's name, which the Worktrees page does before it asks to remove a tree, still answers a person.</summary>
[Lane(TestLane.Integration)]
public sealed class WorktreeRepoLeftProfileTests
{
    private const string Left = "left";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // tracked under 'left', which the profile then no longer names
    private static async Task<(string Id, string Path)> TreeOfARepoThatLeft(WorktreeRig rig, TempGitRepo repo)
    {
        rig.MoreRepos.Add(new RepoEntry(Left, repo.Path));
        var made = await rig.Create(Person(), "feat/stays", repo: Left);
        var id = Assert.NotNull(made.Value.WorktreeId).Value;
        rig.MoreRepos.Clear();
        return (id, made.Value.Path);
    }

    // the app names no repo of its own
    private static CallerContext Person() => new CallerContextBuilder().Human().Build();

    [Fact]
    public async Task A_person_reads_the_tree_by_the_name_of_its_repo_and_removes_it()
    {
        using var rig = await WorktreeRig.Create();
        using var repo = await TempGitRepo.Create();
        var (id, path) = await TreeOfARepoThatLeft(rig, repo);

        var read = await rig.List(Person(), repo: Left);

        var row = Assert.Single(read.Value.Worktrees);
        Assert.Equal((id, Left, false, false), (row.WorktreeId?.Value, row.Repo, row.Dirty, row.NotRead));
        Assert.True((await rig.Remove(Person(), id)).IsSuccess);
        Assert.False(Directory.Exists(path));
        Assert.Empty(await rig.Tracked());
    }

    [Fact]
    public async Task The_read_says_what_git_says_now_and_a_tree_with_changes_is_still_kept()
    {
        using var rig = await WorktreeRig.Create();
        using var repo = await TempGitRepo.Create();
        var (id, path) = await TreeOfARepoThatLeft(rig, repo);
        await File.WriteAllTextAsync(Path.Combine(path, "new.txt"), "work", Token);

        var read = await rig.List(Person(), repo: Left);

        Assert.True(Assert.Single(read.Value.Worktrees).Dirty);
        Assert.Equal(SindriErrors.WorktreeDirty.Code, (await rig.Remove(Person(), id)).Error.Code);
        Assert.True(File.Exists(Path.Combine(path, "new.txt")));
    }

    [Fact]
    public async Task A_repo_that_got_another_name_in_the_profile_is_still_read_by_the_trees_name()
    {
        using var rig = await WorktreeRig.Create();
        using var repo = await TempGitRepo.Create();
        var (id, _) = await TreeOfARepoThatLeft(rig, repo);
        rig.MoreRepos.Add(new RepoEntry("renamed", repo.Path));

        var read = await rig.List(Person(), repo: Left);

        Assert.Equal(id, Assert.Single(read.Value.Worktrees).WorktreeId?.Value);
    }

    [Fact]
    public async Task A_name_that_neither_the_profile_nor_a_tracked_tree_has_is_still_refused()
    {
        using var rig = await WorktreeRig.Create();
        using var repo = await TempGitRepo.Create();
        _ = await TreeOfARepoThatLeft(rig, repo);

        var read = await rig.List(Person(), repo: "nowhere");

        Assert.Equal(SindriErrors.InvalidInput.Code, read.Error.Code);
        Assert.Contains("nowhere is not a repo of the profile", read.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_session_still_reads_only_a_repo_of_the_profile()
    {
        using var rig = await WorktreeRig.Create();
        using var repo = await TempGitRepo.Create();
        _ = await TreeOfARepoThatLeft(rig, repo);

        var read = await rig.List(WorktreeRig.Session(repo: Left));

        Assert.Equal(SindriErrors.InvalidInput.Code, read.Error.Code);
    }
}
