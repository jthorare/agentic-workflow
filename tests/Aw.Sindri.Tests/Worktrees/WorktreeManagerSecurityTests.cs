using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>What the worktree manager refuses (D13): option and path branches, paths as ids, another session's trees, another repo of the profile (to create in, list or release from), the fourth tree of a session, and a tree outside the root.</summary>
[Lane(TestLane.Integration)]
public sealed class WorktreeManagerSecurityTests
{
    [Theory]
    [InlineData("-b")]
    [InlineData("--detach")]
    [InlineData("../escape")]
    [InlineData("a..b")]
    [InlineData("a b")]
    [InlineData("origin/main")]
    [InlineData("refs/heads/x")]
    [InlineData("HEAD")]
    public async Task A_branch_that_looks_like_an_option_or_a_path_is_refused_and_nothing_is_made(string branch)
    {
        using var rig = await WorktreeRig.Create();

        var made = await rig.Create(WorktreeRig.Human(), branch);

        Assert.Equal(SindriErrors.WorktreeInvalid.Code, made.Error.Code);
        Assert.False(Directory.Exists(rig.Root));
        Assert.Empty((await rig.List(WorktreeRig.Human())).Value.Worktrees);
    }

    [Theory]
    [InlineData("-b")]
    [InlineData("--detach")]
    [InlineData("--force")]
    [InlineData("-")]
    [InlineData("main --force")]
    [InlineData("main..HEAD")]
    [InlineData("HEAD:x")]
    [InlineData("HEAD")]
    [InlineData("@~1")]
    [InlineData("")]
    public async Task A_base_that_looks_like_an_option_or_is_not_one_commit_is_SND_WT_001_and_nothing_is_made(string from)
    {
        using var rig = await WorktreeRig.Create();

        var made = await rig.Create(WorktreeRig.Session(), "feat/x", from: from);

        Assert.Equal(SindriErrors.WorktreeInvalid.Code, made.Error.Code);
        Assert.False(Directory.Exists(rig.Root));
        Assert.Empty((await rig.List(WorktreeRig.Human())).Value.Worktrees);
        Assert.Equal("main", await rig.Repo.Git("branch", "--format=%(refname:short)"));
    }

    [Fact]
    public async Task A_base_does_not_lift_the_quota_or_let_a_session_reach_another_repo()
    {
        using var rig = await WorktreeRig.Create();
        var head = await rig.Repo.Git("rev-parse", "HEAD");
        foreach (var branch in new[] { "s/1", "s/2", "s/3" })
        {
            Assert.True((await rig.Create(WorktreeRig.Session(), branch, from: head)).IsSuccess);
        }

        var fourth = await rig.Create(WorktreeRig.Session(), "s/4", from: head);
        var elsewhere = await rig.Create(WorktreeRig.Session(WorktreeRig.Launch2), "s/5", repo: "other", from: "main");

        Assert.Equal(SindriErrors.WorktreeQuota.Code, fourth.Error.Code);
        Assert.Equal(SindriErrors.AuthRefused.Code, elsewhere.Error.Code);
    }

    [Fact]
    public async Task The_base_is_the_remote_main_even_when_a_local_branch_is_named_origin_main()
    {
        using var rig = await WorktreeRig.Create();
        var remote = await rig.Repo.Git("rev-parse", "HEAD");
        _ = await rig.Repo.Git("update-ref", "refs/remotes/origin/main", remote);
        _ = await rig.Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", "not on the remote");
        _ = await rig.Repo.Git("branch", "origin/main", "HEAD");   // why: made by hand (or before the name was refused); the short name 'origin/main' now means this branch to git

        var made = await rig.Create(WorktreeRig.Human(), "feat/next");

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        Assert.Equal(remote, await TempGitRepo.GitOut(made.Value.Path, "rev-parse", "HEAD"));
    }

    [Fact]
    public async Task A_path_is_never_an_id_on_remove()
    {
        using var rig = await WorktreeRig.Create();
        var made = (await rig.Create(WorktreeRig.Session(), "feat/a")).Value;

        var byPath = await rig.Remove(WorktreeRig.Session(), made.Path);

        Assert.Equal(SindriErrors.WorktreeInvalid.Code, byPath.Error.Code);
        Assert.True(Directory.Exists(made.Path));
    }

    [Fact]
    public async Task An_id_nobody_tracks_is_SND_WT_006()
    {
        using var rig = await WorktreeRig.Create();

        var gone = await rig.Remove(WorktreeRig.Human(), "wt_000000000000");

        Assert.Equal(SindriErrors.WorktreeUnknown.Code, gone.Error.Code);
    }

    [Fact]
    public async Task A_session_releases_its_own_tree_and_not_another_sessions()
    {
        using var rig = await WorktreeRig.Create();
        var mine = (await rig.Create(WorktreeRig.Session(WorktreeRig.Launch1), "feat/mine")).Value;
        var theirs = (await rig.Create(WorktreeRig.Session(WorktreeRig.Launch2), "feat/theirs")).Value;

        var foreign = await rig.Remove(WorktreeRig.Session(WorktreeRig.Launch1), theirs.WorktreeId!.Value.Value);
        var own = await rig.Remove(WorktreeRig.Session(WorktreeRig.Launch1), mine.WorktreeId!.Value.Value);

        Assert.Equal(SindriErrors.AuthRefused.Code, foreign.Error.Code);
        Assert.True(Directory.Exists(theirs.Path));
        Assert.True(own.IsSuccess);
    }

    [Fact]
    public async Task A_person_may_remove_a_session_tree()
    {
        using var rig = await WorktreeRig.Create();
        var theirs = (await rig.Create(WorktreeRig.Session(), "feat/theirs")).Value;

        var removed = await rig.Remove(WorktreeRig.Human(), theirs.WorktreeId!.Value.Value);

        Assert.True(removed.IsSuccess);
    }

    [Fact]
    public async Task A_session_works_on_its_own_repo_only()
    {
        using var rig = await WorktreeRig.Create();
        var session = WorktreeRig.Session(repo: "demo");

        var made = await rig.Create(session, "feat/x", repo: "other");   // 'other' is a repo of the profile, so only the session's own repo refuses it
        var listed = await rig.List(session, repo: "other");
        var own = await rig.Create(session, "feat/x", repo: "demo");

        Assert.Equal(SindriErrors.AuthRefused.Code, made.Error.Code);
        Assert.Equal(SindriErrors.AuthRefused.Code, listed.Error.Code);
        Assert.True(own.IsSuccess, own.IsError ? own.Error.Message : null);
        Assert.Empty(await rig.Other.Git("branch", "--list", "feat/x"));
    }

    [Fact]
    public async Task A_session_may_not_release_a_tree_of_another_repo_even_one_its_own_actor_made()
    {
        using var rig = await WorktreeRig.Create();
        var inOther = (await rig.Create(WorktreeRig.Session(WorktreeRig.Launch1, repo: "other"), "feat/theirs")).Value;   // why: the same launch, so the owner matches and only the repo differs

        var released = await rig.Remove(WorktreeRig.Session(WorktreeRig.Launch1, repo: "demo"), inOther.WorktreeId!.Value.Value);

        Assert.Equal("other", inOther.Repo);
        Assert.Equal(SindriErrors.AuthRefused.Code, released.Error.Code);
        Assert.True(Directory.Exists(inOther.Path));
        _ = Assert.Single((await rig.List(WorktreeRig.Human(), repo: "other")).Value.Worktrees, w => w.Tracked);
    }

    [Fact]
    public async Task A_session_holds_at_most_three_trees_and_a_release_frees_a_slot()
    {
        using var rig = await WorktreeRig.Create();
        var session = WorktreeRig.Session();
        var first = (await rig.Create(session, "feat/1")).Value;
        _ = await rig.Create(session, "feat/2");
        _ = await rig.Create(session, "feat/3");

        var fourth = await rig.Create(session, "feat/4");
        var other = await rig.Create(WorktreeRig.Session(WorktreeRig.Launch2), "feat/other");
        _ = await rig.Remove(session, first.WorktreeId!.Value.Value);
        var retried = await rig.Create(session, "feat/4");

        Assert.Equal(SindriErrors.WorktreeQuota.Code, fourth.Error.Code);
        Assert.True(other.IsSuccess);
        Assert.True(retried.IsSuccess);
    }

    [Fact]
    public async Task A_repo_accepts_64_tracked_trees_and_refuses_the_65th()
    {
        using var rig = await WorktreeRig.Create();
        const int expectedCap = 64;   // why: using WorktreeNames.PerRepoCap would let a change to the limit pass unnoticed.
        await rig.SeedTrackedWorktrees(expectedCap - 1);

        var last = await rig.Create(WorktreeRig.Human(), "feat/last");
        var over = await rig.Create(WorktreeRig.Human(), "feat/over");

        Assert.True(last.IsSuccess);
        Assert.Equal(SindriErrors.WorktreeQuota.Code, over.Error.Code);
    }

    [Fact]
    public async Task A_record_whose_folder_is_gone_does_not_count_against_the_repo_quota()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        await rig.SeedTrackedWorktrees(WorktreeNames.PerRepoCap - 1);
        var last = (await rig.Create(human, "feat/last")).Value;

        var full = await rig.Create(human, "feat/next");
        _ = await rig.Repo.Git("worktree", "remove", last.Path);   // why: what a meta sweep or a hand does; nobody tells Sindri, so the record stays
        var next = await rig.Create(human, "feat/next");
        var over = await rig.Create(human, "feat/over");
        var tracked = await rig.Tracked();

        Assert.Equal(SindriErrors.WorktreeQuota.Code, full.Error.Code);
        Assert.True(next.IsSuccess, next.IsError ? next.Error.Message : null);
        Assert.Equal(SindriErrors.WorktreeQuota.Code, over.Error.Code);   // 64 live trees again
        Assert.Equal(last.Path, Assert.Single(tracked, w => !Directory.Exists(w.Path)).Path);   // the stale record is left for sweep and remove
    }

    [Fact]
    public async Task A_record_whose_folder_is_gone_does_not_count_against_the_three_of_a_session_and_making_it_again_does()
    {
        using var rig = await WorktreeRig.Create();
        var session = WorktreeRig.Session();
        var first = (await rig.Create(session, "feat/1")).Value;
        _ = await rig.Create(session, "feat/2");
        _ = await rig.Create(session, "feat/3");

        var full = await rig.Create(session, "feat/4");
        _ = await rig.Repo.Git("worktree", "remove", first.Path);
        var fourth = await rig.Create(session, "feat/4");
        var listed = (await rig.List(session)).Value.Worktrees;
        var firstAgain = await rig.Create(session, "feat/1");
        var held = await rig.Create(session, "feat/2");

        Assert.Equal(SindriErrors.WorktreeQuota.Code, full.Error.Code);
        Assert.True(fourth.IsSuccess, fourth.IsError ? fourth.Error.Message : null);
        Assert.Equal(SindriErrors.WorktreeQuota.Code, firstAgain.Error.Code);   // why: its folder would be a fourth live tree
        Assert.Equal(first.Path, Assert.Single(listed, w => w.Missing).Path);
        Assert.False(Directory.Exists(first.Path));
        Assert.True(held.IsSuccess, held.IsError ? held.Error.Message : null);   // a tree that is there is returned at the limit too
    }

    [Fact]
    public async Task A_tree_whose_folder_is_gone_is_made_again_while_there_is_room()
    {
        using var rig = await WorktreeRig.Create();
        var session = WorktreeRig.Session();
        var first = (await rig.Create(session, "feat/1")).Value;
        _ = await rig.Repo.Git("worktree", "remove", first.Path);

        var again = await rig.Create(session, "feat/1");

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        Assert.Equal(first.WorktreeId, again.Value.WorktreeId);
        Assert.True(Directory.Exists(first.Path));
    }

    [Fact]
    public async Task A_service_caller_is_refused()
    {
        using var rig = await WorktreeRig.Create();

        var made = await rig.Create(new CallerContextBuilder().Service("host").Build(), "feat/x");

        Assert.Equal(SindriErrors.AuthRefused.Code, made.Error.Code);
    }

    [Fact]
    public void The_inspector_refuses_a_path_outside_the_root_and_one_that_is_not_a_direct_child()
    {
        using var home = new TempHome();
        var root = Path.Combine(home.Path, "root");
        _ = Directory.CreateDirectory(root);
        var elsewhere = Directory.CreateDirectory(Path.Combine(home.Path, "elsewhere"));
        _ = Directory.CreateSymbolicLink(Path.Combine(root, "link"), elsewhere.FullName);
        var inspector = new GitWorktreeInspector();

        Assert.True(inspector.IsContained(root, Path.Combine(root, "ok")));
        Assert.False(inspector.IsContained(root, Path.Combine(root, "link")));
        Assert.False(inspector.IsContained(root, Path.Combine(root, "a", "b")));
        Assert.False(inspector.IsContained(root, Path.Combine(root, "..", "x")));
        Assert.False(inspector.IsContained(root, root));
    }
}
