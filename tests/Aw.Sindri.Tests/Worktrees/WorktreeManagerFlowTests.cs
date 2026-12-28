using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>The Ph3 signal of the worktree manager (D13), over a real git repo: create (again after a commit too), list, a dirty or unpushed remove (SND-WT-004), and a sweep that lists only the clean, merged trees, keeps a tree that only moved onto main, and never forces.</summary>
[Lane(TestLane.Integration)]
public sealed class WorktreeManagerFlowTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_puts_the_tree_in_the_one_worktree_root_and_list_shows_it()
    {
        using var rig = await WorktreeRig.Create();

        var made = await rig.Create(WorktreeRig.Human(), "feat/login");
        var listed = await rig.List(WorktreeRig.Human());

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        Assert.Equal(Path.Combine(rig.Root, "feat-login"), made.Value.Path);
        Assert.True(Directory.Exists(made.Value.Path));
        Assert.Matches("^wt_[0-9a-f]{12}$", made.Value.WorktreeId!.Value.Value);
        var view = Assert.Single(listed.Value.Worktrees, w => w.Tracked);
        Assert.Equal(made.Value.WorktreeId, view.WorktreeId);
        Assert.Equal(("demo", "feat/login", WorktreeSettings.GitWorktree), (view.Repo, view.Branch, view.Strategy));
        Assert.False(view.Reclaimable);
        Assert.Contains(Path.GetFileName(made.Value.Path), await rig.Repo.Git("worktree", "list", "--porcelain"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Create_twice_answers_the_same_worktree()
    {
        using var rig = await WorktreeRig.Create();

        var first = await rig.Create(WorktreeRig.Human(), "feat/x");
        var again = await rig.Create(WorktreeRig.Human(), "feat/x");

        Assert.Equal(first.Value.WorktreeId, again.Value.WorktreeId);
        _ = Assert.Single((await rig.List(WorktreeRig.Human())).Value.Worktrees, w => w.Tracked);
    }

    [Fact]
    public async Task Create_again_after_a_commit_in_the_tree_answers_the_same_worktree()
    {
        using var rig = await WorktreeRig.Create();
        var first = await rig.Create(WorktreeRig.Human(), "feat/x");
        await WorktreeRig.Commit(first.Value.Path);
        var head = await TempGitRepo.GitOut(first.Value.Path, "rev-parse", "HEAD");

        var again = await rig.Create(WorktreeRig.Human(), "feat/x");

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        Assert.Equal((first.Value.WorktreeId, first.Value.Path), (again.Value.WorktreeId, again.Value.Path));
        Assert.Equal(head, await TempGitRepo.GitOut(first.Value.Path, "rev-parse", "HEAD"));
        _ = Assert.Single((await rig.List(WorktreeRig.Human())).Value.Worktrees, w => w.Tracked);
    }

    // issue 5488: 'feat/x' and 'feat-x' share the folder 'feat-x' and so the id
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Create_for_the_branch_a_person_switched_the_tree_to_moves_the_record_to_that_branch(bool committed)
    {
        using var rig = await WorktreeRig.Create();
        var first = await rig.Create(WorktreeRig.Human(), "feat/x");
        await TempGitRepo.GitIn(first.Value.Path, "switch", "-q", "-c", "feat-x");
        if (committed)
        {
            await WorktreeRig.Commit(first.Value.Path);
        }

        var again = await rig.Create(WorktreeRig.Human(), "feat-x");

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        Assert.Equal((first.Value.WorktreeId, first.Value.Path, "feat-x"), (again.Value.WorktreeId, again.Value.Path, again.Value.Branch));
        Assert.Equal("feat-x", Assert.Single(await rig.Tracked()).Branch);
        Assert.Equal("feat-x", Assert.Single((await rig.List(WorktreeRig.Human())).Value.Worktrees).Branch);
    }

    [Fact]
    public async Task Create_for_another_branch_in_the_emptied_folder_of_a_tracked_tree_gives_the_record_that_branch()
    {
        using var rig = await WorktreeRig.Create();
        var first = await rig.Create(WorktreeRig.Human(), "feat/x");
        Directory.Delete(first.Value.Path, recursive: true);
        _ = await rig.Repo.Git("worktree", "prune");
        _ = Directory.CreateDirectory(first.Value.Path);   // the folder is still there, with nothing in it: no head to read, so the tree is made again

        var again = await rig.Create(WorktreeRig.Human(), "feat-x");

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        Assert.Equal("feat-x", await TempGitRepo.GitOut(first.Value.Path, "symbolic-ref", "--short", "HEAD"));
        Assert.Equal("feat-x", Assert.Single(await rig.Tracked()).Branch);
    }

    [Fact]
    public async Task Create_with_a_base_commit_starts_the_new_branch_at_that_commit_and_not_at_main()
    {
        using var rig = await WorktreeRig.Create();
        var baseline = await rig.Repo.Git("rev-parse", "HEAD");
        _ = await rig.CommitOnMain("main moves on");

        var made = await rig.Create(WorktreeRig.Human(), "bugfix/eng-1-a1", from: baseline);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        Assert.Equal(baseline, await TempGitRepo.GitOut(made.Value.Path, "rev-parse", "HEAD"));
        Assert.Equal("bugfix/eng-1-a1", await TempGitRepo.GitOut(made.Value.Path, "symbolic-ref", "--short", "HEAD"));
        Assert.Equal(Path.Combine(rig.Root, "bugfix-eng-1-a1"), made.Value.Path);
    }

    [Fact]
    public async Task The_view_names_the_commit_the_tree_was_made_from_on_create_on_asking_again_and_in_the_list()
    {
        using var rig = await WorktreeRig.Create();
        var baseline = await rig.Repo.Git("rev-parse", "HEAD");
        var main = await rig.CommitOnMain("main moves on");
        _ = Directory.CreateDirectory(Path.Combine(rig.Repo.Path, ".claude", "worktrees", "left-behind"));

        var based = await rig.Create(WorktreeRig.Human(), "fix/x", from: baseline);
        var plain = await rig.Create(WorktreeRig.Human(), "fix/y");
        await WorktreeRig.Commit(based.Value.Path);
        var again = await rig.Create(WorktreeRig.Human(), "fix/x", from: "fix/x");
        var listed = (await rig.List(WorktreeRig.Human())).Value.Worktrees;

        Assert.Equal((baseline, main, baseline), (based.Value.BaseCommit, plain.Value.BaseCommit, again.Value.BaseCommit));
        Assert.Equal([baseline, main], listed.Where(w => w.Tracked).Select(w => w.BaseCommit), StringComparer.Ordinal);
        Assert.Null(Assert.Single(listed, w => !w.Tracked).BaseCommit);
    }

    [Fact]
    public async Task Create_with_a_short_sha_as_the_base_starts_at_that_commit()
    {
        using var rig = await WorktreeRig.Create();
        var baseline = await rig.Repo.Git("rev-parse", "HEAD");
        _ = await rig.CommitOnMain("main moves on");

        var made = await rig.Create(WorktreeRig.Human(), "fix/short", from: baseline[..12]);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        Assert.Equal(baseline, await TempGitRepo.GitOut(made.Value.Path, "rev-parse", "HEAD"));
    }

    [Fact]
    public async Task Create_with_a_branch_as_the_base_starts_the_new_branch_at_that_branch_tip()
    {
        using var rig = await WorktreeRig.Create();
        _ = await rig.Repo.Git("branch", "release/1", "HEAD");
        var release = await rig.Repo.Git("rev-parse", "release/1");
        _ = await rig.CommitOnMain("main moves on");

        var made = await rig.Create(WorktreeRig.Human(), "fix/on-release", from: "release/1");

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        Assert.Equal(release, await TempGitRepo.GitOut(made.Value.Path, "rev-parse", "HEAD"));
        Assert.Equal("fix/on-release", await TempGitRepo.GitOut(made.Value.Path, "symbolic-ref", "--short", "HEAD"));
        Assert.Equal(release, await rig.Repo.Git("rev-parse", "release/1"));
    }

    [Fact]
    public async Task Create_with_the_branch_itself_as_the_base_checks_out_an_existing_branch_as_it_is()
    {
        using var rig = await WorktreeRig.Create();
        var first = await rig.Repo.Git("rev-parse", "HEAD");
        _ = await rig.Repo.Git("branch", "feat/pr", first);
        _ = await rig.CommitOnMain("main moves on");

        var withoutBase = await rig.Create(WorktreeRig.Human(), "feat/pr");
        var made = await rig.Create(WorktreeRig.Human(), "feat/pr", from: "feat/pr");

        Assert.Equal(SindriErrors.WorktreeConflict.Code, withoutBase.Error.Code);   // why: without a base the branch would have to sit at main, and nothing is reset
        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        Assert.Equal(first, await TempGitRepo.GitOut(made.Value.Path, "rev-parse", "HEAD"));
        Assert.Equal("feat/pr", await TempGitRepo.GitOut(made.Value.Path, "symbolic-ref", "--short", "HEAD"));
        Assert.Equal(first, await rig.Repo.Git("rev-parse", "feat/pr"));
    }

    [Fact]
    public async Task Create_with_the_remote_branch_as_the_base_makes_the_local_pr_branch_at_the_fetched_head()
    {
        using var rig = await WorktreeRig.Create();
        var head = await rig.Repo.Git("rev-parse", "HEAD");
        _ = await rig.Repo.Git("update-ref", "refs/remotes/origin/feat/pr", head);   // why: what 'git fetch origin feat/pr' leaves, with no remote to fetch from
        _ = await rig.CommitOnMain("main moves on");
        _ = await rig.Repo.Git("branch", "origin/feat/pr", "HEAD");   // a local branch of that name must not stand in for the remote one

        var made = await rig.Create(WorktreeRig.Human(), "feat/pr", from: "origin/feat/pr");

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        Assert.Equal(head, await TempGitRepo.GitOut(made.Value.Path, "rev-parse", "HEAD"));
        Assert.Equal("feat/pr", await TempGitRepo.GitOut(made.Value.Path, "symbolic-ref", "--short", "HEAD"));
    }

    [Fact]
    public async Task Create_with_a_base_other_than_the_tip_of_an_existing_branch_is_SND_WT_002_and_resets_nothing()
    {
        using var rig = await WorktreeRig.Create();
        var first = await rig.Repo.Git("rev-parse", "HEAD");
        _ = await rig.Repo.Git("branch", "feat/pr", first);
        var main = await rig.CommitOnMain("main moves on");

        var made = await rig.Create(WorktreeRig.Human(), "feat/pr", from: main);

        Assert.Equal(SindriErrors.WorktreeConflict.Code, made.Error.Code);
        Assert.Equal(first, await rig.Repo.Git("rev-parse", "feat/pr"));
        Assert.Empty((await rig.List(WorktreeRig.Human())).Value.Worktrees);
    }

    [Fact]
    public async Task Create_with_a_base_the_repo_does_not_have_is_SND_WT_008_and_makes_nothing()
    {
        using var rig = await WorktreeRig.Create();

        var noBranch = await rig.Create(WorktreeRig.Human(), "fix/a", from: "no/such-branch");
        var noCommit = await rig.Create(WorktreeRig.Human(), "fix/b", from: new string('0', 39) + "1");
        var noRemote = await rig.Create(WorktreeRig.Human(), "fix/c", from: "origin/never-fetched");

        Assert.Equal(SindriErrors.WorktreeBaseUnknown.Code, noBranch.Error.Code);
        Assert.Equal(SindriErrors.WorktreeBaseUnknown.Code, noCommit.Error.Code);
        Assert.Equal(SindriErrors.WorktreeBaseUnknown.Code, noRemote.Error.Code);
        Assert.Contains("no/such-branch", noBranch.Error.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(rig.Root));
        Assert.Empty((await rig.List(WorktreeRig.Human())).Value.Worktrees);
        Assert.Equal("main", await rig.Repo.Git("branch", "--format=%(refname:short)"));
    }

    [Fact]
    public async Task Create_again_with_the_same_base_answers_the_same_worktree_also_after_a_commit_in_it()
    {
        using var rig = await WorktreeRig.Create();
        var baseline = await rig.Repo.Git("rev-parse", "HEAD");
        _ = await rig.CommitOnMain("main moves on");
        var first = await rig.Create(WorktreeRig.Human(), "fix/x", from: baseline);
        await WorktreeRig.Commit(first.Value.Path);

        var sameCommit = await rig.Create(WorktreeRig.Human(), "fix/x", from: baseline);
        var ownBranch = await rig.Create(WorktreeRig.Human(), "fix/x", from: "fix/x");
        var noBase = await rig.Create(WorktreeRig.Human(), "fix/x");

        Assert.True(sameCommit.IsSuccess, sameCommit.IsError ? sameCommit.Error.Message : null);
        Assert.True(ownBranch.IsSuccess, ownBranch.IsError ? ownBranch.Error.Message : null);
        Assert.True(noBase.IsSuccess, noBase.IsError ? noBase.Error.Message : null);
        Assert.Equal((first.Value.WorktreeId, first.Value.WorktreeId, first.Value.WorktreeId), (sameCommit.Value.WorktreeId, ownBranch.Value.WorktreeId, noBase.Value.WorktreeId));
        _ = Assert.Single((await rig.List(WorktreeRig.Human())).Value.Worktrees, w => w.Tracked);
    }

    [Fact]
    public async Task Create_again_with_another_base_is_SND_WT_002_and_leaves_the_tree_as_it_is()
    {
        using var rig = await WorktreeRig.Create();
        var baseline = await rig.Repo.Git("rev-parse", "HEAD");
        var main = await rig.CommitOnMain("main moves on");
        var first = await rig.Create(WorktreeRig.Human(), "fix/x", from: baseline);

        var other = await rig.Create(WorktreeRig.Human(), "fix/x", from: main);
        var unknown = await rig.Create(WorktreeRig.Human(), "fix/x", from: "no/such-branch");

        Assert.Equal(SindriErrors.WorktreeConflict.Code, other.Error.Code);
        Assert.Contains(first.Value.WorktreeId!.Value.Value, other.Error.Message, StringComparison.Ordinal);
        Assert.Equal(SindriErrors.WorktreeBaseUnknown.Code, unknown.Error.Code);
        Assert.Equal(baseline, await TempGitRepo.GitOut(first.Value.Path, "rev-parse", "HEAD"));
        _ = Assert.Single((await rig.List(WorktreeRig.Human())).Value.Worktrees, w => w.Tracked);
    }

    [Fact]
    public async Task Remove_of_a_clean_tree_with_an_unpushed_commit_is_SND_WT_004_and_leaves_it_on_disk()
    {
        using var rig = await WorktreeRig.Create();
        var made = (await rig.Create(WorktreeRig.Human(), "feat/unpushed")).Value;
        await WorktreeRig.Commit(made.Path);

        var removed = await rig.Remove(WorktreeRig.Human(), made.WorktreeId!.Value.Value);

        Assert.Equal(SindriErrors.WorktreeDirty.Code, removed.Error.Code);
        Assert.Contains("1 commit", removed.Error.Message, StringComparison.Ordinal);
        Assert.True(Directory.Exists(made.Path));
        _ = Assert.Single((await rig.List(WorktreeRig.Human())).Value.Worktrees, w => w.Tracked);
    }

    [Fact]
    public async Task Remove_counts_unpushed_commits_against_the_upstream_branch_when_there_is_one()
    {
        using var rig = await WorktreeRig.Create();
        var made = (await rig.Create(WorktreeRig.Human(), "feat/pushed")).Value;
        await WorktreeRig.Commit(made.Path);
        _ = await rig.Repo.Git("update-ref", "refs/remotes/origin/feat/pushed", "refs/heads/feat/pushed");   // why: the branch as a push left it, with no remote to push to
        _ = await rig.Repo.Git("config", "branch.feat/pushed.remote", "origin");
        _ = await rig.Repo.Git("config", "branch.feat/pushed.merge", "refs/heads/feat/pushed");
        _ = await rig.Repo.Git("config", "remote.origin.url", "/nowhere");
        _ = await rig.Repo.Git("config", "remote.origin.fetch", "+refs/heads/*:refs/remotes/origin/*");
        await WorktreeRig.Commit(made.Path);

        var ahead = await rig.Remove(WorktreeRig.Human(), made.WorktreeId!.Value.Value);
        _ = await rig.Repo.Git("update-ref", "refs/remotes/origin/feat/pushed", "refs/heads/feat/pushed");
        var pushed = await rig.Remove(WorktreeRig.Human(), made.WorktreeId!.Value.Value);

        Assert.Equal(SindriErrors.WorktreeDirty.Code, ahead.Error.Code);
        Assert.Contains("1 commit", ahead.Error.Message, StringComparison.Ordinal);
        Assert.True(pushed.IsSuccess, pushed.IsError ? pushed.Error.Message : null);
        Assert.False(Directory.Exists(made.Path));
    }

    [Fact]
    public async Task Remove_of_a_tree_whose_branch_was_pushed_without_an_upstream_removes_it()
    {
        using var rig = await WorktreeRig.Create();
        var made = (await rig.Create(WorktreeRig.Human(), "feat/no-upstream")).Value;
        await WorktreeRig.Commit(made.Path);
        _ = await rig.Repo.Git("update-ref", "refs/remotes/origin/feat/no-upstream", "refs/heads/feat/no-upstream");   // why: what 'git push origin feat/no-upstream' (no -u) leaves: the remote branch, and no upstream

        var removed = await rig.Remove(WorktreeRig.Human(), made.WorktreeId!.Value.Value);

        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : null);
        Assert.False(Directory.Exists(made.Path));
    }

    [Fact]
    public async Task Sweep_apply_keeps_a_tree_whose_branch_was_reset_behind_its_base()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        _ = await rig.Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", "second");
        var made = (await rig.Create(human, "fix/x")).Value;
        await TempGitRepo.GitIn(made.Path, "reset", "-q", "--hard", "HEAD~1");   // the tip is now an older commit of main: no commit of its own

        var view = Assert.Single((await rig.List(human)).Value.Worktrees, w => w.Tracked);
        var sweep = await rig.Sweep(human, apply: true);

        Assert.False(view.Merged || view.Reclaimable);
        Assert.Empty(sweep.Value.Reclaimed);
        Assert.True(Directory.Exists(made.Path));
    }

    [Fact]
    public async Task Sweep_apply_keeps_a_fresh_tree_at_its_base_after_main_moved_on()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var made = (await rig.Create(human, "feat/at-base")).Value;
        _ = await rig.Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", "main moves on");   // the tip is now an older commit of main, and still the base

        var view = Assert.Single((await rig.List(human)).Value.Worktrees, w => w.Tracked);
        var sweep = await rig.Sweep(human, apply: true);

        Assert.False(view.Merged || view.Reclaimable);
        Assert.Empty(sweep.Value.Reclaimed);
        Assert.True(Directory.Exists(made.Path));
    }

    [Fact]
    public async Task Sweep_apply_keeps_a_squash_merged_tree_because_a_squash_merge_is_not_detected()
    {
        // why: pinned on purpose. A squash merge leaves the branch's commits out of main, so ancestry can't see it; keeping the tree is the safe side (owner and review, 2026-12-16).
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var made = (await rig.Create(human, "feat/squashed")).Value;
        await File.WriteAllTextAsync(Path.Combine(made.Path, "squashed.txt"), "work", Token);   // why: a real change, so the squash has something to commit (an empty commit squashes to nothing)
        await TempGitRepo.GitIn(made.Path, "add", "squashed.txt");
        await TempGitRepo.GitIn(made.Path, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "-m", "work in squashed");
        _ = await rig.Repo.Git("merge", "--squash", "-q", "feat/squashed");
        _ = await rig.Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "-m", "squash feat/squashed");

        var view = Assert.Single((await rig.List(human)).Value.Worktrees, w => w.Tracked);
        var sweep = await rig.Sweep(human, apply: true);

        Assert.False(view.Merged || view.Reclaimable);
        Assert.Empty(sweep.Value.Reclaimed);
        Assert.True(Directory.Exists(made.Path));
    }

    [Fact]
    public async Task Sweep_apply_keeps_a_fresh_tree_whose_branch_was_fast_forwarded_to_main()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var fresh = (await rig.Create(human, "feat/fresh")).Value;
        var rebased = (await rig.Create(human, "feat/rebased")).Value;
        _ = await rig.Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", "main moves on");
        await TempGitRepo.GitIn(fresh.Path, "merge", "-q", "--ff-only", "main");   // the session catches up before it starts: no commit of its own
        await TempGitRepo.GitIn(rebased.Path, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "rebase", "-q", "main");

        var listed = (await rig.List(human)).Value.Worktrees;
        var sweep = await rig.Sweep(human, apply: true);

        Assert.False(string.Equals(await rig.Repo.Git("rev-parse", "main~1"), await TempGitRepo.GitOut(fresh.Path, "rev-parse", "HEAD"), StringComparison.Ordinal));   // the branch did move off its base
        Assert.All(listed, w => Assert.False(w.Reclaimable || w.Merged));
        Assert.Empty(sweep.Value.Reclaimed);
        Assert.All([fresh, rebased], w => Assert.True(Directory.Exists(w.Path)));
        Assert.Equal(2, (await rig.List(human)).Value.Worktrees.Count(w => w.Tracked));
    }

    [Fact]
    public async Task Remove_of_a_tree_with_changes_is_SND_WT_004_and_leaves_it_as_it_is()
    {
        using var rig = await WorktreeRig.Create();
        var made = (await rig.Create(WorktreeRig.Human(), "feat/dirty")).Value;
        await File.WriteAllTextAsync(Path.Combine(made.Path, "scratch.txt"), "work", Token);

        var removed = await rig.Remove(WorktreeRig.Human(), made.WorktreeId!.Value.Value);

        Assert.Equal(SindriErrors.WorktreeDirty.Code, removed.Error.Code);
        Assert.Contains("scratch.txt", removed.Error.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(made.Path, "scratch.txt")));
        _ = Assert.Single((await rig.List(WorktreeRig.Human())).Value.Worktrees, w => w.Tracked);
    }

    [Fact]
    public async Task Remove_of_a_clean_tree_removes_it_and_stops_tracking_it()
    {
        using var rig = await WorktreeRig.Create();
        var made = (await rig.Create(WorktreeRig.Human(), "feat/clean")).Value;

        var removed = await rig.Remove(WorktreeRig.Human(), made.WorktreeId!.Value.Value);

        Assert.True(removed.IsSuccess);
        Assert.False(Directory.Exists(made.Path));
        Assert.Empty((await rig.List(WorktreeRig.Human())).Value.Worktrees);
    }

    [Fact]
    public async Task Sweep_dry_run_lists_only_clean_merged_trees_and_removes_nothing()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var merged = (await rig.Create(human, "feat/merged")).Value;
        var fresh = (await rig.Create(human, "feat/fresh")).Value;
        var unmerged = (await rig.Create(human, "feat/unmerged")).Value;
        var dirty = (await rig.Create(human, "feat/dirty-merged")).Value;
        await WorktreeRig.Commit(merged.Path);
        await WorktreeRig.Commit(unmerged.Path);
        await WorktreeRig.Commit(dirty.Path);
        await File.WriteAllTextAsync(Path.Combine(dirty.Path, "wip.txt"), "wip", Token);
        await MergeIntoMain(rig, "feat/merged", "feat/dirty-merged");

        var sweep = await rig.Sweep(human);

        Assert.False(sweep.Value.Applied);
        Assert.Equal([merged.WorktreeId], sweep.Value.Reclaimed.Select(w => w.WorktreeId));
        Assert.All([merged, fresh, unmerged, dirty], w => Assert.True(Directory.Exists(w.Path)));
        Assert.Empty(sweep.Value.Skipped);
    }

    [Fact]
    public async Task Sweep_apply_removes_the_clean_merged_tree_and_keeps_every_other()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var merged = (await rig.Create(human, "feat/merged")).Value;
        var dirty = (await rig.Create(human, "feat/dirty-merged")).Value;
        await WorktreeRig.Commit(merged.Path);
        await WorktreeRig.Commit(dirty.Path);
        await File.WriteAllTextAsync(Path.Combine(dirty.Path, "wip.txt"), "wip", Token);
        await MergeIntoMain(rig, "feat/merged", "feat/dirty-merged");

        var sweep = await rig.Sweep(human, apply: true);

        Assert.True(sweep.Value.Applied);
        Assert.Equal([merged.WorktreeId], sweep.Value.Reclaimed.Select(w => w.WorktreeId));
        Assert.False(Directory.Exists(merged.Path));
        Assert.True(File.Exists(Path.Combine(dirty.Path, "wip.txt")));
        Assert.Equal([dirty.WorktreeId], (await rig.List(human)).Value.Worktrees.Select(w => w.WorktreeId));
    }

    [Fact]
    public async Task List_shows_worktrees_nobody_tracks_and_stale_keeps_only_those_and_the_reclaimable()
    {
        using var rig = await WorktreeRig.Create();
        var tracked = (await rig.Create(WorktreeRig.Human(), "feat/tracked")).Value;
        var orphan = Path.Combine(rig.Repo.Path, ".claude", "worktrees", "left-behind");
        _ = Directory.CreateDirectory(orphan);
        var byHand = Path.Combine(Path.GetDirectoryName(rig.Root)!, "by-hand");
        byHand = OperatingSystem.IsMacOS() && byHand.StartsWith("/var/", StringComparison.Ordinal) ? "/private" + byHand : byHand;   // an untracked tree is listed by the real path git reports
        _ = await rig.Repo.Git("worktree", "add", "-b", "by-hand", byHand);

        var all = (await rig.List(WorktreeRig.Human())).Value.Worktrees;
        var stale = (await rig.List(WorktreeRig.Human(), stale: true)).Value.Worktrees;

        var untracked = all.Where(w => !w.Tracked).Select(w => w.Path).ToList();
        Assert.Equal(2, untracked.Count);
        Assert.True(untracked.Contains(orphan, StringComparer.Ordinal) && untracked.Contains(byHand, StringComparer.Ordinal));
        Assert.Equal(all.Count(w => !w.Tracked), stale.Count);
        Assert.DoesNotContain(stale, w => w.WorktreeId == tracked.WorktreeId);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("{}")]
    [InlineData("""{"worktrees": null}""")]
    [InlineData("""{"worktrees": [null]}""")]
    public async Task Damaged_registry_refuses_create_remove_and_sweep_without_creating_orphan_worktrees_or_changing_bytes(string raw)
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var seeded = (await rig.Create(human, "feat/existing")).Value;
        var bytes = System.Text.Encoding.UTF8.GetBytes(raw);
        await File.WriteAllBytesAsync(rig.RegistryFile, bytes, Token);

        var created = await rig.Create(human, "feat/should-not-exist");
        var removed = await rig.Remove(human, seeded.WorktreeId!.Value.Value);
        var swept = await rig.Sweep(human, apply: false);

        Assert.Equal(SindriErrors.WorktreeRegistryUnusable.Code, created.Error.Code);
        Assert.Contains(rig.RegistryFile, created.Error.Message, StringComparison.Ordinal);
        Assert.Equal(SindriErrors.WorktreeRegistryUnusable.Code, removed.Error.Code);
        Assert.Contains(rig.RegistryFile, removed.Error.Message, StringComparison.Ordinal);
        Assert.Equal(SindriErrors.WorktreeRegistryUnusable.Code, swept.Error.Code);
        Assert.Contains(rig.RegistryFile, swept.Error.Message, StringComparison.Ordinal);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(rig.RegistryFile, Token));
        Assert.False(Directory.Exists(Path.Combine(rig.Root, "feat-should-not-exist")));
        Assert.DoesNotContain("feat/should-not-exist", await rig.Repo.Git("branch", "--list", "feat/should-not-exist"), StringComparison.Ordinal);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Unreadable_registry_refuses_create_remove_and_sweep_without_creating_orphan_worktrees_or_changing_bytes()
    {
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "root ignores file permissions");
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var seeded = (await rig.Create(human, "feat/kept")).Value;
        var original = await File.ReadAllBytesAsync(rig.RegistryFile, Token);
        File.SetUnixFileMode(rig.RegistryFile, UnixFileMode.None);
        try
        {
            var created = await rig.Create(human, "feat/unreadable-create");
            var removed = await rig.Remove(human, seeded.WorktreeId!.Value.Value);
            var swept = await rig.Sweep(human, apply: false);

            Assert.Equal(SindriErrors.WorktreeRegistryUnusable.Code, created.Error.Code);
            Assert.Contains(rig.RegistryFile, created.Error.Message, StringComparison.Ordinal);
            Assert.Equal(SindriErrors.WorktreeRegistryUnusable.Code, removed.Error.Code);
            Assert.Contains(rig.RegistryFile, removed.Error.Message, StringComparison.Ordinal);
            Assert.Equal(SindriErrors.WorktreeRegistryUnusable.Code, swept.Error.Code);
            Assert.Contains(rig.RegistryFile, swept.Error.Message, StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(rig.Root, "feat-unreadable-create")));
            Assert.DoesNotContain("feat/unreadable-create", await rig.Repo.Git("branch", "--list", "feat/unreadable-create"), StringComparison.Ordinal);
        }
        finally
        {
            File.SetUnixFileMode(rig.RegistryFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        Assert.Equal(original, await File.ReadAllBytesAsync(rig.RegistryFile, Token));
        var listed = (await rig.List(human)).Value.Worktrees;
        Assert.Equal(seeded.WorktreeId, Assert.Single(listed, w => w.Tracked).WorktreeId);
    }

    private static async Task MergeIntoMain(WorktreeRig rig, params string[] branches)
    {
        foreach (var branch in branches)
        {
            _ = await rig.Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "merge", "--no-ff", "-q", "-m", "merge " + branch, branch);
        }
    }

    // issue 6199: a paused run goes on in its tree, so nothing that sweeps may take it, even when its work is merged
    [Fact]
    public async Task Sweep_apply_keeps_a_merged_tree_of_a_paused_run()
    {
        using var rig = await WorktreeRig.Create();
        var tree = Path.Combine(rig.Repo.Path, ".claude", "worktrees", "wf-demo-1-1-build");
        _ = await rig.Repo.Git("worktree", "add", "-q", "-b", "wf/demo/1-1-build/work", tree);
        _ = await rig.Repo.Git("-C", tree, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", "work");
        _ = await rig.Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "merge", "-q", "--no-ff", "-m", "merge", "wf/demo/1-1-build/work");

        var swept = await rig.Sweep(WorktreeRig.Human(), apply: true);

        Assert.Empty(swept.Value.Reclaimed);
        Assert.True(Directory.Exists(tree));
    }

    [Fact]
    public async Task Sixty_four_workflow_trees_do_not_stop_a_session_from_making_its_own()
    {
        using var rig = await WorktreeRig.Create();
        for (var i = 1; i <= 64; i++)
        {
            _ = await rig.Repo.Git("worktree", "add", "-q", "-b", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"wf/demo/1-{i}-build/work"), Path.Combine(rig.Repo.Path, ".claude", "worktrees", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"wf-demo-1-{i}-build")));
        }

        var made = await rig.Create(WorktreeRig.Session(), "feat/own");

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : string.Empty);
    }
}
