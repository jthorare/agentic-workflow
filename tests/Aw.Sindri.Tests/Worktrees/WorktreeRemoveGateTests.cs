using Aw.Kernel.Testing;
using Aw.Sindri.Core;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// A remove in three steps (issue 5497, PR 5587 review): it marks its tree under the command gate, lets git delete outside the gate and drops the record under the gate again. While git deletes,
/// every other command gets the gate and only that tree is busy. The mark goes when the remove ends, however it ends, and a stop is the one thing that ends git. Model: specs/tla/WorktreeRemove.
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
    public async Task Git_ends_with_a_stop_and_not_with_the_caller_and_the_mark_goes_with_it()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/endless")).Value;
        var id = tree.WorktreeId!.Value.Value;
        var record = Assert.Single(await rig.Tracked());
        var reached = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.BeforeGitRemove = async (folder, stop) =>
        {
            _ = reached.TrySetResult(stop);
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, stop).ConfigureAwait(false);   // a git that never ends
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

        Assert.True(gitToken.IsCancellationRequested, "a stop ends the git child");
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => removing.WaitAsync(_patience, TimeProvider.System, Token));
        Assert.Null(rig.Removals.Since(tree.WorktreeId.Value));
        _ = Assert.Single(await rig.Tracked());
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
}
