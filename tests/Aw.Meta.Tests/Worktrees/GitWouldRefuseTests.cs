using System.Globalization;
using Aw.Meta.Core.Commands;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Worktrees;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Worktrees;

/// <summary>Issue 4552: git's own clean check runs before the move, so a tree "git worktree remove" would refuse stays whole at its lane path.</summary>
public sealed class GitWouldRefuseTests
{
    private const string Lane = "/work/.claude/worktrees/lane";
    private const string Moved = Lane + ".removing-7";
    private readonly MetaWorld _world = new();

    private static string Stamp(int minutes) => A.At(minutes).ToString("O", CultureInfo.InvariantCulture);

    // The inspection sees a clean tree (status with --untracked-files=all); git's own check (plain status --porcelain) answers <porcelain>.
    private async Task<SweepOutcome> Sweep(string porcelain, string remove)
    {
        _ = _world.Runner
            .When("git fetch", string.Empty)
            .When("rev-parse --verify --quiet origin/main", "mainsha\n")
            .When("worktree list --porcelain", "worktree /work\nHEAD aaaaaaa\nbranch refs/heads/main\n\nworktree " + Lane + "\nHEAD bbbbbbb\nbranch refs/heads/feat\n")
            .When("gh pr list", "[{\"number\":7,\"state\":\"MERGED\",\"headRefName\":\"feat\",\"headRefOid\":\"bbbbbbb\",\"mergedAt\":\"" + Stamp(90) + "\"}]")
            .When("--not origin/main", "0\n")
            .When("--not --remotes", "0\n")
            .When("status --porcelain", request => new CommandResult(0, request.Argv.Contains("--untracked-files=all", StringComparer.Ordinal) ? string.Empty : porcelain, string.Empty, TimedOut: false))
            .When("rev-parse --show-toplevel", request => new CommandResult(0, request.Cwd + "\n", string.Empty, TimedOut: false))
            .When("worktree move", string.Empty)
            .When("worktree remove", string.Empty, remove.Length == 0 ? 0 : 1)
            .When("worktree prune", string.Empty);
        _world.WorktreeFiles.Touch(Lane, A.At(60));
        await _world.Ready();
        var swept = await _world.Sweeper.Sweep(new TeamConfig("t", "/work", ["api"], "meta"), WorktreeScope.All, SweepMode.Remove, "sweep", CancellationToken.None);
        Assert.True(swept.IsSuccess);
        return swept.Value;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_tree_git_would_refuse_stays_at_its_path_with_no_move_and_no_remove()
    {
        var outcome = await Sweep("?? notes.txt\n", remove: string.Empty);

        var kept = Assert.Single(outcome.Kept, r => string.Equals(r.Path, Lane, StringComparison.Ordinal));
        Assert.Equal(["git would refuse: 1 uncommitted or untracked file(s)"], kept.Reasons);
        Assert.Equal(1, outcome.Failed);
        Assert.DoesNotContain(_world.Runner.Lines, l => l.Contains("worktree move", StringComparison.Ordinal));
        Assert.DoesNotContain(_world.Runner.Lines, l => l.Contains("worktree remove", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_remove_refused_after_a_clean_check_leaves_the_tree_at_the_moved_path()
    {
        var outcome = await Sweep(string.Empty, remove: "refused");

        var kept = Assert.Single(outcome.Kept, r => string.Equals(r.Path, Lane, StringComparison.Ordinal));
        Assert.Contains(kept.Reasons, r => r.EndsWith("(left at " + Moved + ")", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_clean_check_asks_for_untracked_files_whatever_the_status_config_says()
    {
        _ = await Sweep(string.Empty, remove: string.Empty);

        var check = Assert.Single(_world.Runner.Lines, l => l.Contains("status --porcelain", StringComparison.Ordinal) && !l.Contains("--untracked-files=all", StringComparison.Ordinal));
        Assert.Contains("--untracked-files=normal", check, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_remove_asks_git_to_count_untracked_files_whatever_the_status_config_says()
    {
        _ = await Sweep(string.Empty, remove: string.Empty);

        var remove = Assert.Single(_world.Runner.Lines, l => l.Contains("worktree remove", StringComparison.Ordinal));
        Assert.Contains("-c status.showUntrackedFiles=all worktree remove", remove, StringComparison.Ordinal);
    }
}
