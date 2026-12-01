using Aw.Meta.Core.Commands;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Worktrees;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Worktrees;

/// <summary>Issue 4604: the inspector reads how long a worktree's lock has stood from the time of git's lock file and the clock.</summary>
public sealed class LockAgeInspectionTests
{
    private const string Lane = "/work/.claude/worktrees/lane";
    private const string GitDirectory = "/work/.git/worktrees/lane";
    private readonly MetaWorld _world = new();

    private static TeamConfig Team() => new("t", "/work", ["api"], "meta");

    // The main worktree and one locked lane tree with no pull request. `gitDirectory` is what "git rev-parse --absolute-git-dir" prints in the tree; null means git fails.
    private void Script(string? gitDirectory)
    {
        _ = _world.Runner
            .When("rev-parse --verify --quiet origin/main", "mainsha\n")
            .When("worktree list --porcelain", "worktree /work\nHEAD aaaaaaa\nbranch refs/heads/main\n\nworktree " + Lane + "\nHEAD bbbbbbb\nbranch refs/heads/feat\nlocked shots queued\n")
            .When("gh pr list", "[]")
            .When("--not origin/main", "0\n")
            .When("--not --remotes", "0\n")
            .When("status --porcelain", string.Empty)
            .When("rev-parse --show-toplevel", request => new CommandResult(0, request.Cwd + "\n", string.Empty, TimedOut: false))
            .When("rev-parse --absolute-git-dir", request => gitDirectory is not null && string.Equals(request.Cwd, Lane, StringComparison.Ordinal)
                ? new CommandResult(0, gitDirectory + "\n", string.Empty, TimedOut: false)
                : new CommandResult(128, string.Empty, "fatal: not a git repository\n", TimedOut: false));
        _world.WorktreeFiles.Touch(Lane, A.At(0));
    }

    private async Task<WorktreeReport> LaneReport()
    {
        var result = await _world.Inspector.Inspect(Team(), WorktreeScope.All, fetch: false, onlyPath: null, CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        return Assert.Single(result.Value, w => w.Path == Lane);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_locked_trees_reason_says_how_long_ago_the_lock_file_was_written()
    {
        Script(GitDirectory);
        _world.WorktreeFiles.SetLock(GitDirectory, _world.Clock.GetUtcNow().AddHours(-3));

        var report = await LaneReport();

        Assert.Equal(WorktreeDecision.Kept, report.Decision);
        Assert.Contains("locked for 3 h (git worktree lock): shots queued", report.Reasons, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task When_the_lock_files_time_can_not_be_read_the_reason_is_printed_with_no_age()
    {
        Script(GitDirectory);   // git names the directory, and no lock time is known for it

        var report = await LaneReport();

        Assert.Contains("locked (git worktree lock): shots queued", report.Reasons, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task When_git_can_not_name_the_trees_git_directory_the_reason_is_printed_with_no_age()
    {
        Script(gitDirectory: null);
        _world.WorktreeFiles.SetLock(GitDirectory, _world.Clock.GetUtcNow().AddHours(-3));

        var report = await LaneReport();

        Assert.Equal(WorktreeDecision.Kept, report.Decision);
        Assert.Contains("locked (git worktree lock): shots queued", report.Reasons, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_tree_with_no_lock_is_not_asked_for_its_git_directory()
    {
        _ = _world.Runner.When("worktree list --porcelain", "worktree /work\nHEAD aaaaaaa\nbranch refs/heads/main\n\nworktree " + Lane + "\nHEAD bbbbbbb\nbranch refs/heads/feat\n");
        Script(GitDirectory);

        _ = await LaneReport();

        Assert.DoesNotContain(_world.Runner.Lines, static l => l.Contains("--absolute-git-dir", StringComparison.Ordinal));
    }
}
