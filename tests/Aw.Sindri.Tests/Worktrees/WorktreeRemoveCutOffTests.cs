using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// A remove is never left half done (issue 5497), over a real git repo. 'git worktree remove' deletes the tree's '.git' first and its files after, so a git that is killed part-way leaves a folder
/// git no longer knows: the record stays, the folder counts against the quota and no later remove can check it. A caller that goes away must not kill it, and a folder that is in that state
/// already is refused with a message that says what it is and what to do.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class WorktreeRemoveCutOffTests
{
    private const int Files = 30_000;   // why: enough that git is still deleting when the caller's cancellation lands (about half a second of deleting)

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // ignored files, as a build leaves them: git removes them with the tree and they don't make it dirty
    private static async Task FillWithIgnoredFiles(WorktreeRig rig, string tree)
    {
        var info = Directory.CreateDirectory(Path.Combine(rig.Repo.Path, ".git", "info"));   // why: the test repo is made without git's templates, so it has no 'info' folder
        await File.AppendAllTextAsync(Path.Combine(info.FullName, "exclude"), "obj/\n", Token);
        for (var folder = 0; folder < Files / 1000; folder++)
        {
            var path = Path.Combine(tree, "obj", "d" + folder.ToString(System.Globalization.CultureInfo.InvariantCulture));
            _ = Directory.CreateDirectory(path);
            for (var file = 0; file < 1000; file++)
            {
                await File.WriteAllBytesAsync(Path.Combine(path, "f" + file.ToString(System.Globalization.CultureInfo.InvariantCulture)), [], Token);
            }
        }
    }

    [Fact]
    public async Task A_remove_whose_caller_goes_away_while_git_deletes_the_tree_still_removes_all_of_it()
    {
        using var rig = await WorktreeRig.Create();
        var made = (await rig.Create(WorktreeRig.Human(), "feat/big")).Value;
        await FillWithIgnoredFiles(rig, made.Path);
        var record = Assert.Single(await rig.Tracked());
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var goesAway = Task.Run(
            async () =>
            {
                while (File.Exists(Path.Combine(made.Path, ".git")))   // git deletes the '.git' file first: from here on it is deleting the tree
                {
                    await Task.Delay(1, Token);
                }

                await caller.CancelAsync();
            },
            Token);

        _ = await Record.ExceptionAsync(async () => await rig.Removal.Remove(record, caller.Token));
        await goesAway;

        Assert.False(Directory.Exists(made.Path), $"{made.Path} was left half removed");
        Assert.DoesNotContain(Path.GetFileName(made.Path), await rig.Repo.Git("worktree", "list", "--porcelain"), StringComparison.Ordinal);
        Assert.Empty(await rig.Tracked());
    }

    [Fact]
    public async Task The_trust_entry_of_a_removed_tree_goes_also_when_its_caller_has_left()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/trusted")).Value.Path;
        using var caller = new CancellationTokenSource();
        var trust = new TrustOfACallerWhoLeaves(caller);

        var removed = await new GitWorktrees(trust).Remove(tree, caller.Token);

        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : null);
        Assert.Equal([tree], trust.Removed, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Remove_of_a_folder_a_cut_off_remove_left_says_what_it_is_and_goes_through_once_the_folder_is_deleted()
    {
        using var rig = await WorktreeRig.Create();
        var made = (await rig.Create(WorktreeRig.Human(), "feat/half")).Value;
        await WorktreeRig.Commit(made.Path);
        var tip = await TempGitRepo.GitOut(made.Path, "rev-parse", "HEAD");
        await File.WriteAllTextAsync(Path.Combine(made.Path, "left.txt"), "left", Token);
        File.Delete(Path.Combine(made.Path, ".git"));   // what a 'git worktree remove' that was killed part-way leaves: the folder, without its '.git'
        var id = made.WorktreeId!.Value.Value;

        var refused = await rig.Remove(WorktreeRig.Human(), id);
        var create = await rig.Create(WorktreeRig.Human(), "feat/half");
        var still = Directory.Exists(made.Path);
        Directory.Delete(made.Path, recursive: true);   // the fix the message names
        var removed = await rig.Remove(WorktreeRig.Human(), id);

        Assert.Equal(SindriErrors.WorktreeDirty.Code, refused.Error.Code);
        Assert.Contains("no longer a git worktree", refused.Error.Message, StringComparison.Ordinal);
        Assert.Contains("sindri worktree remove " + id, refused.Error.Message, StringComparison.Ordinal);
        Assert.Contains($"The branch feat/half still exists at {tip}, with 1 commit that no remote branch and no main branch holds.", refused.Error.Message, StringComparison.Ordinal);
        Assert.Contains("whether they hold uncommitted work is unknown", refused.Error.Message, StringComparison.Ordinal);
        Assert.Equal(SindriErrors.WorktreeDirty.Code, create.Error.Code);   // a create over the leftover gets the same plain words, not git's "fatal: already exists"
        Assert.Contains("delete the folder yourself, then create again", create.Error.Message, StringComparison.Ordinal);
        Assert.True(still);   // never deleted for the person: git can't check what is in it
        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : null);
        Assert.Empty(await rig.Tracked());
        Assert.DoesNotContain(Path.GetFileName(made.Path), await rig.Repo.Git("worktree", "list", "--porcelain"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_leftover_message_says_when_its_branch_is_gone_and_never_counts_what_it_cannot_read()
    {
        using var rig = await WorktreeRig.Create();
        var made = (await rig.Create(WorktreeRig.Human(), "feat/lost")).Value;
        await File.WriteAllTextAsync(Path.Combine(made.Path, "left.txt"), "left", Token);
        File.Delete(Path.Combine(made.Path, ".git"));
        _ = await rig.Repo.Git("worktree", "prune");   // why: git keeps a branch that a worktree it still lists has checked out
        _ = await rig.Repo.Git("branch", "-D", "feat/lost");

        var refused = await rig.Remove(WorktreeRig.Human(), made.WorktreeId!.Value.Value);

        Assert.Equal(SindriErrors.WorktreeDirty.Code, refused.Error.Code);
        Assert.Contains("The branch feat/lost is gone from the repo, so its commits can't be looked up.", refused.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("0 commits", refused.Error.Message, StringComparison.Ordinal);
        Assert.True(Directory.Exists(made.Path));
    }

    [Fact]
    public async Task A_remove_whose_caller_left_while_git_ran_still_drops_the_record_and_tells_the_boards()
    {
        using var rig = await WorktreeRig.Create();
        var told = new Told();
        rig.Tracking = told;
        var made = (await rig.Create(WorktreeRig.Human(), "feat/left")).Value;
        var record = Assert.Single(await rig.Tracked());
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        rig.BeforeGitRemove = (_, _) => caller.CancelAsync();   // the client goes away as git starts

        var removed = await rig.Removal.Remove(record, caller.Token);

        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : null);
        Assert.False(Directory.Exists(made.Path));
        Assert.Empty(await rig.Tracked());
        Assert.Equal([record.Ref], told.Released);
    }

    private sealed class Told : IWorktreeTracking
    {
        internal List<string> Released { get; } = [];

        public ValueTask Track(ManagedWorktree worktree, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask Release(ManagedWorktree worktree, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();   // a release given the caller's token would end here
            Released.Add(worktree.Ref);
            return ValueTask.CompletedTask;
        }
    }

    // the caller leaves once the tree is gone, right before its trust entry goes: an entry edited under the caller's token would stay
    private sealed class TrustOfACallerWhoLeaves(CancellationTokenSource caller) : IAgentTrust
    {
        internal List<string> Removed { get; } = [];

        public ValueTask<Result<Unit>> Trust(string directory, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Ok());

        public async ValueTask<Result<Unit>> Untrust(string directory, CancellationToken cancellationToken)
        {
            await caller.CancelAsync();
            cancellationToken.ThrowIfCancellationRequested();
            Removed.Add(directory);
            return Results.Ok();
        }
    }
}
