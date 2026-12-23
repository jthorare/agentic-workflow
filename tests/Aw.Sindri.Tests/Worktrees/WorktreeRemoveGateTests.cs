using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.RemoveWorktree;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// A remove in three steps (issue 5497, PR 5587 review): it marks its tree under the command gate, lets git delete outside the gate and drops the record under the gate again. While git deletes,
/// every other command gets the gate and only that tree is busy. The mark goes when the remove ends, however it ends, and nothing ends git: not its caller and not a stop. Model: specs/tla/WorktreeRemove.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class WorktreeRemoveGateTests
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(10);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // holds every remove of 'path' where git would start, until the test lets it go; 'reached' ends when the first one got there
    private static (Task Reached, TaskCompletionSource Go) HoldGit(WorktreeRig rig, string path)
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.BeforeGitRemove = async (folder, stop) =>
        {
            if (string.Equals(folder, path, StringComparison.Ordinal))
            {
                _ = reached.TrySetResult();
                await go.Task.WaitAsync(stop).ConfigureAwait(false);
            }
        };
        return (reached.Task, go);
    }

    [Fact]
    public async Task While_git_deletes_a_tree_the_gate_is_free_and_only_that_tree_is_busy()
    {
        using var rig = await WorktreeRig.Create();
        var slow = (await rig.Create(WorktreeRig.Human(), "feat/slow")).Value;
        var other = (await rig.Create(WorktreeRig.Human(), "feat/other")).Value;
        var (reached, go) = HoldGit(rig, slow.Path);

        var removing = rig.Remove(WorktreeRig.Human(), slow.WorktreeId!.Value.Value).AsTask();
        await reached.WaitAsync(_patience, TimeProvider.System, Token);

        using (var held = await rig.Gate.Enter(Token))
        {
            Assert.NotNull(held);   // any other command gets the gate at once
        }

        var again = await rig.Remove(WorktreeRig.Human(), slow.WorktreeId.Value.Value).AsTask().WaitAsync(_patience, TimeProvider.System, Token);
        Assert.Equal(SindriErrors.WorktreeInUse.Code, again.Error.Code);
        Assert.Contains("is being removed since", again.Error.Message, StringComparison.Ordinal);
        var made = await rig.Create(WorktreeRig.Human(), "feat/slow").AsTask().WaitAsync(_patience, TimeProvider.System, Token);
        Assert.Equal(SindriErrors.WorktreeInUse.Code, made.Error.Code);
        Assert.Contains("is being removed since", made.Error.Message, StringComparison.Ordinal);
        var listed = (await rig.List(WorktreeRig.Human())).Value.Worktrees;
        Assert.True(listed.Single(w => w.WorktreeId == slow.WorktreeId).RemovingSince.HasValue);
        Assert.Null(listed.Single(w => w.WorktreeId == other.WorktreeId).RemovingSince);
        Assert.True((await rig.Remove(WorktreeRig.Human(), other.WorktreeId!.Value.Value).AsTask().WaitAsync(_patience, TimeProvider.System, Token)).IsSuccess, "another tree is removed while this one's git runs");

        go.SetResult();
        Assert.True((await removing.WaitAsync(_patience, TimeProvider.System, Token)).IsSuccess);
        Assert.False(Directory.Exists(slow.Path));
        Assert.Empty(await rig.Tracked());
        Assert.Null(rig.Removals.Since(slow.WorktreeId.Value));
    }

    [Fact]
    public async Task A_list_that_read_the_tree_while_it_was_removed_still_says_so_when_the_remove_ends_first()
    {
        using var rig = await WorktreeRig.Create();
        var slow = (await rig.Create(WorktreeRig.Human(), "feat/slow")).Value;
        var (reached, go) = HoldGit(rig, slow.Path);
        var removing = rig.Remove(WorktreeRig.Human(), slow.WorktreeId!.Value.Value).AsTask();
        await reached.WaitAsync(_patience, TimeProvider.System, Token);
        rig.ListInspector = new EndsAfterRead(rig.Inspector, async () =>
        {
            go.SetResult();
            Assert.True((await removing.WaitAsync(_patience, TimeProvider.System, Token)).IsSuccess);
        });

        var listed = (await rig.List(WorktreeRig.Human())).Value.Worktrees;

        Assert.True(Assert.Single(listed).RemovingSince.HasValue);   // what it read is from during the remove: the page reads again
    }

    [Fact]
    public async Task A_list_that_read_the_tree_before_its_remove_started_says_it_is_being_removed()
    {
        using var rig = await WorktreeRig.Create();
        var slow = (await rig.Create(WorktreeRig.Human(), "feat/slow")).Value;
        var (reached, go) = HoldGit(rig, slow.Path);
        Task<Result<RemovedManagedWorktree>>? removing = null;
        rig.ListInspector = new EndsAfterRead(rig.Inspector, async () =>
        {
            removing = rig.Remove(WorktreeRig.Human(), slow.WorktreeId!.Value.Value).AsTask();
            await reached.WaitAsync(_patience, TimeProvider.System, Token);
        });

        var listed = (await rig.List(WorktreeRig.Human())).Value.Worktrees;

        Assert.True(Assert.Single(listed).RemovingSince.HasValue);
        go.SetResult();
        Assert.True((await removing!.WaitAsync(_patience, TimeProvider.System, Token)).IsSuccess);
    }

    [Fact]
    public async Task A_tree_that_became_dirty_after_the_checks_is_left_by_git_and_its_mark_is_cleared()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/edited")).Value;
        var id = tree.WorktreeId!.Value.Value;
        var note = Path.Combine(tree.Path, "note.txt");
        rig.BeforeGitRemove = (_, _) => File.WriteAllTextAsync(note, "written between the checks and git", Token);

        var refused = await rig.Remove(WorktreeRig.Human(), id);

        Assert.Equal(SindriErrors.WorktreeDirty.Code, refused.Error.Code);
        Assert.True(File.Exists(note));
        Assert.Null(rig.Removals.Since(tree.WorktreeId.Value));
        _ = Assert.Single(await rig.Tracked());

        rig.BeforeGitRemove = null;
        File.Delete(note);
        Assert.True((await rig.Remove(WorktreeRig.Human(), id)).IsSuccess, "the mark of the refused remove must not block the next one");
    }

    [Fact]
    public async Task Neither_the_caller_nor_a_stop_ends_git_and_a_stop_answers_the_caller_at_once()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/endless")).Value;
        var id = tree.WorktreeId!.Value.Value;
        var record = Assert.Single(await rig.Tracked());
        var reached = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.BeforeGitRemove = async (folder, stop) =>
        {
            _ = reached.TrySetResult(stop);
            await go.Task.WaitAsync(stop).ConfigureAwait(false);   // a git that takes long
            _ = ended.TrySetResult();
        };
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var removing = rig.Removal.Remove(record, caller.Token).AsTask();
        var gitToken = await reached.Task.WaitAsync(_patience, TimeProvider.System, Token);
        await caller.CancelAsync();

        Assert.False(gitToken.IsCancellationRequested, "the caller went away: git must go on");
        Assert.True(rig.Removals.Since(tree.WorktreeId.Value).HasValue);
        using (var held = await rig.Gate.Enter(Token))
        {
            Assert.NotNull(held);   // a git that never ends holds no gate
        }

        rig.GateLock.Stop();   // what 'sindri stop' does

        var answered = await removing.WaitAsync(_patience, TimeProvider.System, Token);
        Assert.True(answered.IsError, "git has not ended, so the remove is not done");
        Assert.Equal(SindriErrors.CommandBusy.Code, answered.Error.Code);
        Assert.Contains("the process is stopping", answered.Error.Message, StringComparison.Ordinal);
        Assert.False(gitToken.IsCancellationRequested, "a git that is killed while it deletes leaves a folder without '.git' that nothing can check");
        Assert.Null(rig.Removals.Since(tree.WorktreeId.Value));
        _ = Assert.Single(await rig.Tracked());   // the next remove drops it: After_a_restart_the_next_remove_finishes_a_remove_whose_folder_is_gone_already

        _ = go.TrySetResult();
        await ended.Task.WaitAsync(_patience, TimeProvider.System, Token);   // git itself went on
    }

    [Fact]
    public async Task A_remove_that_a_stop_refuses_says_so_and_never_blames_another_command()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/stopped")).Value;
        rig.GateLock.Stop();

        var refused = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value);

        Assert.True(refused.IsError);
        Assert.Equal(SindriErrors.CommandBusy.Code, refused.Error.Code);
        Assert.Contains("the process is stopping", refused.Error.Message, StringComparison.Ordinal);
        Assert.True(Directory.Exists(tree.Path));
    }

    [Theory]
    [InlineData("feat/again")]   // the same branch, made again
    [InlineData("feat-again")]   // another branch in the same folder: the id comes from the path, so it is the same
    public async Task A_remove_decided_before_the_tree_was_made_again_leaves_the_new_tree(string branch)
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/again")).Value;
        var seen = Assert.Single(await rig.Tracked());   // what a sweep or board_settle read before it waited for the gate
        Directory.Delete(tree.Path, recursive: true);
        var made = (await rig.Create(WorktreeRig.Human(), branch)).Value;
        Assert.Equal(tree.WorktreeId, made.WorktreeId);

        var refused = await rig.Removal.Remove(seen, Token);

        Assert.True(refused.IsError, "it deleted the tree that was just created");
        Assert.Equal(SindriErrors.WorktreeInUse.Code, refused.Error.Code);
        Assert.Contains("made again", refused.Error.Message, StringComparison.Ordinal);
        Assert.True(Directory.Exists(made.Path));
        Assert.Equal(branch, Assert.Single(await rig.Tracked()).Branch);
        Assert.True((await rig.Remove(WorktreeRig.Human(), made.WorktreeId!.Value.Value)).IsSuccess, "a remove that reads the new record goes through");
    }

    [Fact]
    public async Task After_a_restart_the_next_remove_finishes_a_remove_whose_folder_is_gone_already()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/done")).Value;
        Directory.Delete(tree.Path, recursive: true);   // git ended; the process died before the record was dropped, and its marks with it

        var removed = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value);

        Assert.True(removed.IsSuccess);
        Assert.Empty(await rig.Tracked());
    }

    // the real inspector; the remove ends between the list's read of the tree and the list's answer
    private sealed class EndsAfterRead(IWorktreeInspector inner, Func<Task> end) : IWorktreeInspector
    {
        public async ValueTask<WorktreeState> Inspect(ManagedWorktree worktree, CancellationToken cancellationToken)
        {
            var state = await inner.Inspect(worktree, cancellationToken);
            await end();
            return state;
        }

        public ValueTask<bool> IsBranchName(string repoRoot, string branch, CancellationToken cancellationToken) => inner.IsBranchName(repoRoot, branch, cancellationToken);

        public bool IsContained(string root, string path) => inner.IsContained(root, path);

        public bool FolderExists(string path) => inner.FolderExists(path);

        public ValueTask<string?> Unpushed(ManagedWorktree worktree, CancellationToken cancellationToken) => inner.Unpushed(worktree, cancellationToken);

        public ValueTask<string?> HeldBy(string path, CancellationToken cancellationToken) => inner.HeldBy(path, cancellationToken);

        public ValueTask<IReadOnlyList<UntrackedWorktree>> Untracked(string repoRoot, IReadOnlySet<string> tracked, CancellationToken cancellationToken) => inner.Untracked(repoRoot, tracked, cancellationToken);

        public ValueTask<string> StatusSummary(string path, CancellationToken cancellationToken) => inner.StatusSummary(path, cancellationToken);

        public ValueTask<string?> HeadCommit(string path, CancellationToken cancellationToken) => inner.HeadCommit(path, cancellationToken);

        public ValueTask<string?> CurrentBranch(string path, CancellationToken cancellationToken) => inner.CurrentBranch(path, cancellationToken);
    }
}
