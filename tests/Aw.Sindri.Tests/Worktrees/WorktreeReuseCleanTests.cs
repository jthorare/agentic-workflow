using System.Diagnostics;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.CreateWorktree;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>'worktree create --reuse-clean' over real git: an idle clean merged tree is re-pointed in place of a new one, and a dirty, unmerged or foreign tree never is.</summary>
public sealed class WorktreeReuseCleanTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Makes a tree on <paramref name="branch"/>, commits in it and merges it into main with a merge commit: clean and merged.</summary>
    private static async Task<WorktreeView> MergedTree(WorktreeRig rig, CallerContext caller, string branch)
    {
        var made = (await rig.Create(caller, branch)).Value;
        await WorktreeRig.Commit(made.Path);
        _ = await rig.Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "merge", "--no-ff", "-q", "-m", "merge " + branch, branch);
        return made;
    }

    [Fact, Trait("Lane", "integration")]
    public async Task An_idle_clean_merged_tree_is_re_pointed_keeping_its_path_and_id()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var old = await MergedTree(rig, human, "feat/old");
        var main = await rig.Repo.Git("rev-parse", "HEAD");
        var calls = new RecordingWorktrees();
        rig.Decorate = inner => calls.Wrap(inner);

        var view = await rig.Create(human, "feat/new", reuseClean: true);

        Assert.True(view.IsSuccess, view.IsError ? view.Error.Message : null);
        Assert.Equal((old.Path, old.WorktreeId), (view.Value.Path, view.Value.WorktreeId));
        Assert.Equal(0, calls.Ensures);
        Assert.Equal(1, calls.Reuses);
        var row = Assert.Single(await rig.Tracked());
        Assert.Equal(("feat/new", main), (row.Branch, row.BaseCommit));
        Assert.Equal("feat/new", await TempGitRepo.GitOut(old.Path, "rev-parse", "--abbrev-ref", "HEAD"));
        Assert.Equal(main, await TempGitRepo.GitOut(old.Path, "rev-parse", "HEAD"));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Asking_again_for_the_re_pointed_branch_returns_the_same_tree()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var old = await MergedTree(rig, human, "feat/old");

        var first = (await rig.Create(human, "feat/new", reuseClean: true)).Value;
        var again = await rig.Create(human, "feat/new", reuseClean: true);

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        Assert.Equal((old.Path, first.WorktreeId), (again.Value.Path, again.Value.WorktreeId));
        _ = Assert.Single(await rig.Tracked());
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_dirty_merged_tree_is_never_reused()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var old = await MergedTree(rig, human, "feat/old");
        await File.WriteAllTextAsync(Path.Combine(old.Path, "wip.txt"), "unsaved", Token);

        var view = (await rig.Create(human, "feat/new", reuseClean: true)).Value;

        Assert.False(string.Equals(old.Path, view.Path, StringComparison.Ordinal));
        Assert.Equal("feat/old", Assert.Single(await rig.Tracked(), w => string.Equals(w.Path, old.Path, StringComparison.Ordinal)).Branch);
        Assert.True(File.Exists(Path.Combine(old.Path, "wip.txt")));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_clean_tree_whose_branch_is_not_merged_is_never_reused()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var old = (await rig.Create(human, "feat/old")).Value;
        await WorktreeRig.Commit(old.Path);   // work of its own, not merged

        var view = (await rig.Create(human, "feat/new", reuseClean: true)).Value;

        Assert.False(string.Equals(old.Path, view.Path, StringComparison.Ordinal));
        Assert.Equal("feat/old", Assert.Single(await rig.Tracked(), w => string.Equals(w.Path, old.Path, StringComparison.Ordinal)).Branch);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_tree_of_another_owner_is_never_reused()
    {
        using var rig = await WorktreeRig.Create();
        var old = await MergedTree(rig, WorktreeRig.Human(), "feat/old");

        var view = (await rig.Create(WorktreeRig.Session(), "feat/new", reuseClean: true)).Value;

        Assert.False(string.Equals(old.Path, view.Path, StringComparison.Ordinal));
        Assert.Equal("feat/old", Assert.Single(await rig.Tracked(), w => string.Equals(w.Path, old.Path, StringComparison.Ordinal)).Branch);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Two_parallel_requests_never_get_the_same_path()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var old = await MergedTree(rig, human, "feat/old");

        var both = await Task.WhenAll(rig.Create(human, "feat/a", reuseClean: true).AsTask(), rig.Create(human, "feat/b", reuseClean: true).AsTask());

        Assert.All(both, r => Assert.True(r.IsSuccess, r.IsError ? r.Error.Message : null));
        Assert.False(string.Equals(both[0].Value.Path, both[1].Value.Path, StringComparison.Ordinal));
        _ = Assert.Single(both, r => string.Equals(r.Value.Path, old.Path, StringComparison.Ordinal));
        Assert.Equal(2, (await rig.Tracked()).Count);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_git_switch_that_fails_puts_the_old_record_back_and_creates_as_usual()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var old = await MergedTree(rig, human, "feat/old");
        var calls = new RecordingWorktrees { FailReuse = true };
        rig.Decorate = inner => calls.Wrap(inner);

        var view = (await rig.Create(human, "feat/new", reuseClean: true)).Value;

        Assert.Equal(1, calls.Reuses);
        Assert.Equal(1, calls.Ensures);
        Assert.False(string.Equals(old.Path, view.Path, StringComparison.Ordinal));
        var tracked = await rig.Tracked();
        Assert.Equal(2, tracked.Count);
        var restored = Assert.Single(tracked, w => string.Equals(w.Path, old.Path, StringComparison.Ordinal));
        Assert.Equal("feat/old", restored.Branch);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_branch_that_exists_at_another_commit_is_not_reset_by_a_reuse()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var old = await MergedTree(rig, human, "feat/old");
        _ = await rig.Repo.Git("branch", "feat/taken", "HEAD~1");

        var view = await rig.Create(human, "feat/taken", reuseClean: true);

        Assert.True(view.IsError);
        Assert.Equal("feat/old", Assert.Single(await rig.Tracked(), w => string.Equals(w.Path, old.Path, StringComparison.Ordinal)).Branch);
        Assert.Equal(await rig.Repo.Git("rev-parse", "HEAD~1"), await rig.Repo.Git("rev-parse", "feat/taken"));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Without_the_flag_a_merged_tree_stays_and_a_new_one_is_made()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var old = await MergedTree(rig, human, "feat/old");

        var view = (await rig.Create(human, "feat/new")).Value;

        Assert.False(string.Equals(old.Path, view.Path, StringComparison.Ordinal));
        Assert.Equal(2, (await rig.Tracked()).Count);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_reuse_claim_time_is_reported_and_bounded()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        _ = await MergedTree(rig, human, "feat/old");
        var clock = Stopwatch.StartNew();

        var view = await rig.Create(human, "feat/new", reuseClean: true);

        clock.Stop();
        Assert.True(view.IsSuccess);
        TestContext.Current.SendDiagnosticMessage($"reuse-clean claim: {clock.ElapsedMilliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture)} ms");
        Assert.True(clock.ElapsedMilliseconds < 5000, $"{clock.ElapsedMilliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture)} ms");
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_cancelled_switch_leaves_the_registry_as_it_was()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var old = await MergedTree(rig, human, "feat/old");
        rig.Decorate = inner => new RecordingWorktrees { CancelReuse = true }.Wrap(inner);

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await rig.Create(human, "feat/new", reuseClean: true));

        var row = Assert.Single(await rig.Tracked());
        Assert.Equal(("feat/old", old.Path), (row.Branch, row.Path));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_tree_a_process_works_in_is_never_taken()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var old = await MergedTree(rig, human, "feat/old");
        rig.DecorateInspector = inner => new SpyInspector(inner) { Holder = "pid 42 (claude)" };

        var view = (await rig.Create(human, "feat/new", reuseClean: true)).Value;

        Assert.False(string.Equals(view.Path, old.Path, StringComparison.Ordinal));
        Assert.Equal("feat/old", Assert.Single(await rig.Tracked(), w => string.Equals(w.Path, old.Path, StringComparison.Ordinal)).Branch);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_clove_record_under_a_git_profile_is_never_taken()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var old = await MergedTree(rig, human, "feat/old");
        var record = Assert.Single(await rig.Tracked());
        _ = (await rig.Registry.Add(record with { Strategy = "clove" }, Token)).Value;
        var calls = new RecordingWorktrees();
        rig.Decorate = inner => calls.Wrap(inner);

        var view = (await rig.Create(human, "feat/new", reuseClean: true)).Value;

        Assert.False(string.Equals(view.Path, old.Path, StringComparison.Ordinal));
        Assert.Equal(0, calls.Reuses);
        Assert.Equal("feat/old", await TempGitRepo.GitOut(old.Path, "rev-parse", "--abbrev-ref", "HEAD"));
        Assert.Equal("feat/old", Assert.Single(await rig.Tracked(), w => string.Equals(w.Path, old.Path, StringComparison.Ordinal)).Branch);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Under_a_clove_profile_reuse_refuses_and_a_normal_create_happens()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var old = await MergedTree(rig, human, "feat/old");
        var git = new GitWorktrees();
        var clove = new LaunchWorktrees(git, git, static _ => ValueTask.FromResult<WorktreeSettings?>(new WorktreeSettings(WorktreeSettings.Clove)), static _ => null);
        var record = Assert.Single(await rig.Tracked());
        _ = (await rig.Registry.Add(record with { Strategy = WorktreeSettings.Clove }, Token)).Value;
        var calls = new RecordingWorktrees { ForceStrategy = WorktreeSettings.Clove, ReuseVia = clove };
        rig.Decorate = inner => calls.Wrap(inner);

        var direct = await clove.Reuse(old.Path, "feat/new", await rig.Repo.Git("rev-parse", "HEAD"), Token);
        var view = (await rig.Create(human, "feat/new", reuseClean: true)).Value;

        Assert.True(direct.IsError);
        Assert.Equal(1, calls.Reuses);
        Assert.Equal(1, calls.Ensures);
        Assert.False(string.Equals(view.Path, old.Path, StringComparison.Ordinal));
        Assert.Equal("feat/old", await TempGitRepo.GitOut(old.Path, "rev-parse", "--abbrev-ref", "HEAD"));
        Assert.Equal("feat/old", Assert.Single(await rig.Tracked(), w => string.Equals(w.Path, old.Path, StringComparison.Ordinal)).Branch);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Asking_again_for_a_re_pointed_branch_from_another_base_is_SND_WT_002()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        _ = await MergedTree(rig, human, "feat/old");
        _ = await rig.Repo.Git("branch", "other", "HEAD~1");
        _ = (await rig.Create(human, "feat/new", reuseClean: true)).Value;

        var again = await rig.Create(human, "feat/new", from: "other", reuseClean: true);
        var same = await rig.Create(human, "feat/new", from: await rig.Repo.Git("rev-parse", "HEAD"), reuseClean: true);

        Assert.True(again.IsError);
        Assert.Equal(SindriErrors.WorktreeConflict.Code, again.Error.Code);
        Assert.True(same.IsSuccess, same.IsError ? same.Error.Message : null);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_claim_inspects_at_most_eight_candidates_oldest_first()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        await rig.SeedTrackedWorktrees(60);   // empty folders: never reclaimable
        var merged = await MergedTree(rig, human, "feat/old");   // the newest record, so past the eighth
        var spy = new SpyInspector(rig.Inspector);
        rig.DecorateInspector = _ => spy;

        var view = (await rig.Create(human, "feat/new", reuseClean: true)).Value;

        Assert.Equal(IdleWorktreeClaim.MaxScanned, spy.Inspected);
        Assert.False(string.Equals(view.Path, merged.Path, StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_tree_nobody_can_be_ruled_out_of_is_never_reused()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var old = await MergedTree(rig, human, "feat/old");
        var spy = new SpyInspector(rig.Inspector) { Holder = WorktreeHolders.Unknown };
        rig.DecorateInspector = _ => spy;

        var view = (await rig.Create(human, "feat/new", reuseClean: true)).Value;

        Assert.False(string.Equals(old.Path, view.Path, StringComparison.Ordinal));
    }

    private sealed class SpyInspector(IWorktreeInspector inner) : IWorktreeInspector
    {
        internal int Inspected { get; private set; }

        internal string? Holder { get; init; }

        public ValueTask<bool> IsBranchName(string repoRoot, string branch, CancellationToken cancellationToken) => inner.IsBranchName(repoRoot, branch, cancellationToken);

        public bool IsContained(string root, string path) => inner.IsContained(root, path);

        public bool FolderExists(string path) => inner.FolderExists(path);

        public ValueTask<WorktreeState> Inspect(ManagedWorktree worktree, CancellationToken cancellationToken)
        {
            Inspected++;
            return inner.Inspect(worktree, cancellationToken);
        }

        public ValueTask<string?> Unpushed(ManagedWorktree worktree, CancellationToken cancellationToken) => inner.Unpushed(worktree, cancellationToken);

        public ValueTask<string?> HeldBy(string path, CancellationToken cancellationToken) => Holder is null ? inner.HeldBy(path, cancellationToken) : ValueTask.FromResult<string?>(Holder);

        public ValueTask<IReadOnlyList<UntrackedWorktree>> Untracked(string repoRoot, IReadOnlySet<string> tracked, CancellationToken cancellationToken) => inner.Untracked(repoRoot, tracked, cancellationToken);

        public ValueTask<string> StatusSummary(string path, CancellationToken cancellationToken) => inner.StatusSummary(path, cancellationToken);

        public ValueTask<string?> HeadCommit(string path, CancellationToken cancellationToken) => inner.HeadCommit(path, cancellationToken);

        public ValueTask<string?> CurrentBranch(string path, CancellationToken cancellationToken) => inner.CurrentBranch(path, cancellationToken);
    }

    private sealed class RecordingWorktrees
    {
        internal int Ensures { get; private set; }

        internal bool CancelReuse { get; init; }

        internal string? ForceStrategy { get; init; }

        internal ILaunchWorktrees? ReuseVia { get; init; }

        internal int Reuses { get; private set; }

        internal bool FailReuse { get; init; }

        internal ILaunchWorktrees Wrap(ILaunchWorktrees inner) => new Spy(this, inner);

        private sealed class Spy(RecordingWorktrees owner, ILaunchWorktrees inner) : ILaunchWorktrees
        {
            public ValueTask<string> Strategy(CancellationToken cancellationToken) => owner.ForceStrategy is { } forced ? ValueTask.FromResult(forced) : inner.Strategy(cancellationToken);

            public ValueTask<Result<WorktreeCheckout>> Ensure(WorktreeRequest request, CancellationToken cancellationToken)
            {
                owner.Ensures++;
                return inner.Ensure(request, cancellationToken);
            }

            public ValueTask<Result<Unit>> Reuse(string path, string branch, string baseCommit, CancellationToken cancellationToken)
            {
                owner.Reuses++;
                cancellationToken.ThrowIfCancellationRequested();
                if (owner.CancelReuse)
                {
                    throw new OperationCanceledException();
                }

                return owner.ReuseVia is { } via ? via.Reuse(path, branch, baseCommit, cancellationToken) : owner.FailReuse ? ValueTask.FromResult<Result<Unit>>(SindriErrors.WorktreeGitFailed.With("forced")) : inner.Reuse(path, branch, baseCommit, cancellationToken);
            }

            public ValueTask<Result<string>> BaseOf(string repoRoot, string reference, CancellationToken cancellationToken) => inner.BaseOf(repoRoot, reference, cancellationToken);

            public ValueTask<Result<Unit>> Remove(string path, CancellationToken cancellationToken) => inner.Remove(path, cancellationToken);

            public ValueTask<Result<string>> Root(string repoRoot, CancellationToken cancellationToken) => inner.Root(repoRoot, cancellationToken);
        }
    }

    // issue 5497: a remove deletes outside the command gate, so a create can run while the tree it would re-point is being deleted
    [Fact, Trait("Lane", "integration")]
    public async Task A_tree_that_is_being_removed_is_never_reused()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var old = await MergedTree(rig, human, "feat/old");
        var (removing, go) = await HeldRemove(rig, human, old);

        var view = await rig.Create(human, "feat/new", reuseClean: true);

        Assert.True(view.IsSuccess, view.IsError ? view.Error.ToString() : null);
        Assert.NotEqual(old.Path, view.Value.Path, StringComparer.Ordinal);
        go.SetResult();
        Assert.True((await removing).IsSuccess);
        Assert.True(Directory.Exists(view.Value.Path));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Asking_again_for_a_re_pointed_branch_while_its_tree_is_being_removed_is_SND_WT_007()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var old = await MergedTree(rig, human, "feat/old");
        var repointed = (await rig.Create(human, "feat/new", reuseClean: true)).Value;
        Assert.Equal(old.Path, repointed.Path);
        var (removing, go) = await HeldRemove(rig, human, repointed);

        var again = await rig.Create(human, "feat/new", reuseClean: true);

        Assert.True(again.IsError, "a tree that is being deleted was handed out");
        Assert.Equal(SindriErrors.WorktreeInUse.Code, again.Error.Code);
        go.SetResult();
        Assert.True((await removing).IsSuccess);
    }

    private static async Task<(Task<Result<Features.RemoveWorktree.RemovedManagedWorktree>> Removing, TaskCompletionSource Go)> HeldRemove(WorktreeRig rig, CallerContext caller, WorktreeView tree)
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.BeforeGitRemove = async (_, _) =>
        {
            reached.SetResult();
            await go.Task;
        };
        var removing = rig.Remove(caller, tree.WorktreeId!.Value.Value).AsTask();
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Token);
        return (removing, go);
    }
}
