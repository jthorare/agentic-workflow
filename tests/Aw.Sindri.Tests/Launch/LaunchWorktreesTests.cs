using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Worktrees;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The launch's worktrees: the live profile's strategy picks git or clove per call, a ref becomes its 40-hex commit, and the root comes from the host, not the repo.</summary>
[Lane(TestLane.Integration)]
public sealed class LaunchWorktreesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static LaunchWorktrees With(IWorktrees git, IWorktrees clove, WorktreeSettings? settings, Dictionary<string, string>? env = null) =>
        new(git, clove, _ => ValueTask.FromResult(settings), name => env?.GetValueOrDefault(name));

    [Fact]
    public async Task The_clove_strategy_sends_the_request_to_clove_and_git_otherwise()
    {
        const string Sha = "1111111111111111111111111111111111111111";
        var git = new FakeWorktrees().WithRepo("/r", Sha);
        var clove = new FakeWorktrees().WithRepo("/r", Sha);
        var request = new WorktreeRequest("/r", Sha, "b", "/r/.claude/worktrees/b");

        var viaClove = await With(git, clove, new WorktreeSettings(WorktreeSettings.Clove)).Ensure(request, Token);
        var viaGit = await With(git, clove, settings: null).Ensure(request with { Branch = "c", Path = "/r/.claude/worktrees/c" }, Token);

        Assert.Equal([request], clove.Requests);
        _ = Assert.Single(git.Requests);
        Assert.True(viaClove.IsSuccess && viaGit.IsSuccess);
        Assert.Equal(WorktreeSettings.Clove, await With(git, clove, new WorktreeSettings(WorktreeSettings.Clove)).Strategy(Token));
        Assert.Equal(WorktreeSettings.GitWorktree, await With(git, clove, new WorktreeSettings()).Strategy(Token));
    }

    [Fact]
    public async Task BaseOf_turns_a_ref_into_its_full_commit_and_refuses_an_option()
    {
        using var repo = await TempGitRepo.Create();
        var worktrees = LaunchWorktrees.Git();

        var head = await worktrees.BaseOf(repo.Path, "main", Token);
        var option = await worktrees.BaseOf(repo.Path, "--all", Token);
        var missing = await worktrees.BaseOf(repo.Path, "no-such-branch", Token);

        Assert.Equal(await repo.Git("rev-parse", "HEAD"), head.Value);
        Assert.Equal(SindriErrors.WorktreeInvalid.Code, option.Error.Code);
        Assert.Equal(SindriErrors.WorktreeBaseUnknown.Code, missing.Error.Code);
    }

    [Fact]
    public async Task BaseOf_in_a_folder_git_cannot_read_is_a_git_failure_not_an_unknown_base()
    {
        using var home = new TempHome();

        var failed = await LaunchWorktrees.Git().BaseOf(Path.Combine(home.Path, "gone"), "main", Token);

        Assert.Equal(SindriErrors.WorktreeGitFailed.Code, failed.Error.Code);
    }

    [Fact]
    public async Task The_root_is_the_environment_then_the_profile_then_the_default()
    {
        var git = new FakeWorktrees();
        Dictionary<string, string> home = new(StringComparer.Ordinal) { ["HOME"] = "/home/owner" };

        Assert.Equal("/srv/wt", (await With(git, git, new WorktreeSettings(Root: "/p"), new(home, StringComparer.Ordinal) { ["AW_WORKTREE_ROOT"] = "/srv/wt" }).Root("/work/web", Token)).Value);
        Assert.Equal("/p/web", (await With(git, git, new WorktreeSettings(Root: "/p"), home).Root("/work/web", Token)).Value);
        Assert.Equal("/home/owner/repos/aw-wt/web", (await With(git, git, settings: null, home).Root("/work/web", Token)).Value);
    }

    [Fact]
    public async Task An_attended_open_worktree_goes_through_the_adapter_on_its_own_branch_at_HEAD()
    {
        using var repo = await TempGitRepo.Create();
        var worktree = Path.Combine(repo.Path, ".claude", "worktrees", "wf-x-1");
        var request = A.LaunchRequest().Build() with { RepoPath = repo.Path, Worktree = worktree, Attended = true };

        var error = await LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, Token);

        Assert.Null(error);
        Assert.Equal(AttendedOpen.Branch(request.Launch), await TempGitRepo.GitOut(worktree, "symbolic-ref", "--short", "HEAD"));
        Assert.Equal(await repo.Git("rev-parse", "HEAD"), await TempGitRepo.GitOut(worktree, "rev-parse", "HEAD"));
    }
}
