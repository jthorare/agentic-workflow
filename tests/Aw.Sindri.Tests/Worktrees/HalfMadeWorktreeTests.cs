using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// A 'git worktree add' that was killed in its checkout leaves a tree that is 'locked initializing', on the right branch and commit, with an empty index (issue 6016). Nothing hands such a tree out.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class HalfMadeWorktreeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // what a killed git leaves: its own lock is still on the tree
    private static async Task CutOff(string repo, string worktree) => _ = await TempGitRepo.GitOut(repo, "worktree", "lock", "--reason", "initializing", worktree);

    [Fact]
    public async Task A_half_made_tree_is_not_handed_out()
    {
        using var rig = await WorktreeRig.Create();
        var head = await rig.Repo.Git("rev-parse", "HEAD");
        var request = new WorktreeRequest(rig.Repo.Path, head, "feat/half", Path.Combine(rig.Root, "feat-half"));
        var git = new GitWorktrees();
        Assert.True((await git.Create(request, Token)).IsSuccess);
        await CutOff(rig.Repo.Path, request.Path);

        var again = await git.Create(request, Token);

        Assert.True(again.IsError);
        Assert.Equal(SindriErrors.WorktreeGitFailed.Code, again.Error.Code);
        Assert.Contains("half made", again.Error.Message, StringComparison.Ordinal);
        Assert.True(Directory.Exists(request.Path));   // nothing is deleted
    }

    [Fact]
    public async Task A_launch_does_not_start_in_a_half_made_tree()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/half")).Value;
        await CutOff(rig.Repo.Path, tree.Path);

        var error = await LaunchWorktree.Ensure(LaunchWorktrees.Git(), A.LaunchRequest().Build() with { RepoPath = rig.Repo.Path, Worktree = tree.Path }, Token);

        Assert.Equal(SindriErrors.LaunchRepoMissing.Code, error?.Code);
        Assert.Contains("half made", error?.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tree_the_owner_locked_is_still_handed_out()
    {
        using var rig = await WorktreeRig.Create();
        var head = await rig.Repo.Git("rev-parse", "HEAD");
        var request = new WorktreeRequest(rig.Repo.Path, head, "feat/kept", Path.Combine(rig.Root, "feat-kept"));
        var git = new GitWorktrees();
        Assert.True((await git.Create(request, Token)).IsSuccess);
        _ = await rig.Repo.Git("worktree", "lock", "--reason", "keep it", request.Path);

        Assert.True((await git.Create(request, Token)).IsSuccess);
    }

    // why: a create the caller tracks already answers from the record, and a git that a stop left running may still be writing that tree
    [Fact]
    public async Task A_tracked_tree_asked_for_again_while_half_made_is_not_handed_out()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/gone")).Value;
        Directory.Delete(tree.Path, recursive: true);
        _ = await rig.Repo.Git("worktree", "prune");
        Assert.True((await rig.Create(WorktreeRig.Human(), "feat/gone")).IsSuccess);   // git makes the folder again
        await CutOff(rig.Repo.Path, tree.Path);                                       // ...and has not finished its checkout

        var third = await rig.Create(WorktreeRig.Human(), "feat/gone");

        Assert.True(third.IsError);
        Assert.Contains("half made", third.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reused_tree_asked_for_again_while_half_made_is_not_handed_out()
    {
        using var rig = await WorktreeRig.Create();
        Assert.True((await rig.Create(WorktreeRig.Human(), "feat/idle")).IsSuccess);
        var reused = (await rig.Create(WorktreeRig.Human(), "feat/next", reuseClean: true)).Value;
        await CutOff(rig.Repo.Path, reused.Path);

        var again = await rig.Create(WorktreeRig.Human(), "feat/next", reuseClean: true);

        Assert.True(again.IsError);
        Assert.Contains("half made", again.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_refusal_says_to_wait_first_and_names_nothing_that_deletes_work()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/words")).Value;
        await CutOff(rig.Repo.Path, tree.Path);

        var why = HalfMadeWorktree.Why(tree.Path);

        Assert.NotNull(why);
        Assert.DoesNotContain("--force", why, StringComparison.Ordinal);
        Assert.DoesNotContain("worktree remove", why, StringComparison.Ordinal);
        var steps = new[] { "try again in a minute", "ps -axww -o pid,args", "wait until it has ended", "look into the folder", "worktree unlock", "move the folder aside", "git worktree prune" };
        var places = steps.Select(step => why.IndexOf(step, StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, places);
        Assert.Equal(places.Order(), places);
    }

    // why: the note is there for the whole add, its post-checkout hook too, so another start can meet a checkout that still runs
    [Fact]
    public async Task The_refusal_of_a_noted_tree_says_to_wait_first_and_then_to_delete_the_note()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/noted")).Value;
        Assert.Null(await UnfinishedMark.Set(rig.Repo.Path, tree.Path, Token));

        var why = HalfMadeWorktree.Why(tree.Path);

        Assert.NotNull(why);
        Assert.Contains("did not see it finish", why, StringComparison.Ordinal);
        var steps = new[] { "may still be running", "try again in a minute", "no git or hook", "look into the folder", "worktree remove", "--force", "then delete " };
        var places = steps.Select(step => why.IndexOf(step, StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.DoesNotContain(-1, places);
        Assert.Equal(places.Order(), places);
    }

    // why: a remove that fails part-way takes git's entry and leaves the folder; no 'git worktree' command works on it then
    [Fact]
    public async Task The_refusal_of_a_noted_tree_that_git_no_longer_knows_names_no_git_command()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/forgotten")).Value;
        Assert.Null(await UnfinishedMark.Set(rig.Repo.Path, tree.Path, Token));
        var pointer = await File.ReadAllTextAsync(Path.Combine(tree.Path, ".git"), Token);
        Directory.Delete(pointer.Trim()["gitdir: ".Length..], recursive: true);

        var why = HalfMadeWorktree.Why(tree.Path);

        Assert.NotNull(why);
        Assert.Contains("git no longer knows", why, StringComparison.Ordinal);
        Assert.Contains("delete the folder", why, StringComparison.Ordinal);
        Assert.DoesNotContain("worktree remove", why, StringComparison.Ordinal);
    }
}
