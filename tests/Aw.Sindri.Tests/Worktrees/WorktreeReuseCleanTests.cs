using System.Diagnostics;
using Aw.Kernel;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Worktrees;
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

    private sealed class RecordingWorktrees
    {
        internal int Ensures { get; private set; }

        internal int Reuses { get; private set; }

        internal bool FailReuse { get; init; }

        internal ILaunchWorktrees Wrap(ILaunchWorktrees inner) => new Spy(this, inner);

        private sealed class Spy(RecordingWorktrees owner, ILaunchWorktrees inner) : ILaunchWorktrees
        {
            public ValueTask<string> Strategy(CancellationToken cancellationToken) => inner.Strategy(cancellationToken);

            public ValueTask<Result<WorktreeCheckout>> Ensure(WorktreeRequest request, CancellationToken cancellationToken)
            {
                owner.Ensures++;
                return inner.Ensure(request, cancellationToken);
            }

            public ValueTask<Result<Unit>> Reuse(string path, string branch, string baseCommit, CancellationToken cancellationToken)
            {
                owner.Reuses++;
                return owner.FailReuse ? ValueTask.FromResult<Result<Unit>>(Aw.Sindri.Core.SindriErrors.WorktreeGitFailed.With("forced")) : inner.Reuse(path, branch, baseCommit, cancellationToken);
            }

            public ValueTask<Result<string>> BaseOf(string repoRoot, string reference, CancellationToken cancellationToken) => inner.BaseOf(repoRoot, reference, cancellationToken);

            public ValueTask<Result<Unit>> Remove(string path, CancellationToken cancellationToken) => inner.Remove(path, cancellationToken);

            public ValueTask<Result<string>> Root(string repoRoot, CancellationToken cancellationToken) => inner.Root(repoRoot, cancellationToken);
        }
    }
}
