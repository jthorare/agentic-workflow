using System.Globalization;
using Aw.Meta.Core.Commands;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Worktrees;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Worktrees;

/// <summary>Issue 4552: a tree left at "&lt;path&gt;.removing-&lt;n&gt;" by a refused remove is removed in place on the next sweep, never moved again.</summary>
public sealed class RemovingLeftoverTests
{
    private const string Left = "/work/.claude/worktrees/lane.removing-7";
    private readonly MetaWorld _world = new();

    private static string Stamp(int minutes) => A.At(minutes).ToString("O", CultureInfo.InvariantCulture);

    // The shared checkout and the tree of pull request 7's branch "feat", merged at minute 90, untouched since minute 60.
    private async Task<SweepOutcome> Sweep(string remove)
    {
        _ = _world.Runner
            .When("git fetch", string.Empty)
            .When("rev-parse --verify --quiet origin/main", "mainsha\n")
            .When("worktree list --porcelain", "worktree /work\nHEAD aaaaaaa\nbranch refs/heads/main\n\nworktree " + Left + "\nHEAD bbbbbbb\nbranch refs/heads/feat\n")
            .When("gh pr list", "[{\"number\":7,\"state\":\"MERGED\",\"headRefName\":\"feat\",\"headRefOid\":\"bbbbbbb\",\"mergedAt\":\"" + Stamp(90) + "\"}]")
            .When("--not origin/main", "0\n")
            .When("--not --remotes", "0\n")
            .When("status --porcelain", string.Empty)
            .When("rev-parse --show-toplevel", request => new CommandResult(0, request.Cwd + "\n", string.Empty, TimedOut: false))
            .When("worktree remove", string.Empty, remove.Length == 0 ? 0 : 1)
            .When("worktree prune", string.Empty);
        _world.WorktreeFiles.Touch(Left, A.At(60));
        await _world.Ready();
        var swept = await _world.Sweeper.Sweep(new TeamConfig("t", "/work", ["api"], "meta"), WorktreeScope.All, SweepMode.Remove, "sweep", CancellationToken.None);
        Assert.True(swept.IsSuccess);
        return swept.Value;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_leftover_is_removed_in_place_and_never_moved()
    {
        var outcome = await Sweep(remove: string.Empty);

        Assert.Contains(outcome.Removed, r => string.Equals(r.Path, Left, StringComparison.Ordinal));
        Assert.DoesNotContain(_world.Runner.Lines, l => l.Contains("worktree move", StringComparison.Ordinal));
        Assert.Contains(_world.Runner.Lines, l => l.Contains("worktree remove " + Left, StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_refused_remove_of_a_leftover_says_where_it_stays()
    {
        var outcome = await Sweep(remove: "refused");

        var kept = Assert.Single(outcome.Kept, r => string.Equals(r.Path, Left, StringComparison.Ordinal));
        Assert.Contains(kept.Reasons, r => r.StartsWith("git refused to remove it: ", StringComparison.Ordinal) && r.EndsWith("(left at " + Left + ")", StringComparison.Ordinal));
        Assert.DoesNotContain(_world.Runner.Lines, l => l.Contains("worktree move", StringComparison.Ordinal));
    }
}
