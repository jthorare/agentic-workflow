using System.Globalization;
using Aw.Meta.Core.Commands;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Watch;
using Aw.Meta.Core.Worktrees;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Worktrees;

/// <summary>
/// Issue 4552: the merge watch removed a lane's own worktree because its branch's pull request merged. With worktrees.keepBranchTrees on, a
/// non-gate branch tree of an ended pull request is kept until the lane's --done names it, and every removal moves the tree aside first, so a
/// refused removal never leaves a half-deleted tree at the lane's path.
/// </summary>
public sealed class KeepBranchTreesTests
{
    private const string Lane = "/work/.claude/worktrees/lane";
    private const string Moved = Lane + ".removing-7";
    private const string KeptReason = "kept until the lane's --done names it (worktrees.keepBranchTrees)";
    private readonly MetaWorld _world = new();

    // Clean, idle, merged branch tree; the switch is on.
    private static WorktreeFacts Merged() => new() { Path = "/wt/lane", Branch = "lane", PrNumber = 7, PrState = PrState.Merged, KeepBranchTrees = true };

    [Fact, Trait("Lane", "unit")]
    public void With_the_switch_on_a_clean_idle_merged_branch_tree_is_kept_until_done()
    {
        var verdict = WorktreeRules.Judge(Merged());

        Assert.Equal(WorktreeDecision.Kept, verdict.Decision);
        Assert.Contains(KeptReason, verdict.Reasons, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void With_the_switch_on_done_makes_the_branch_tree_removable()
    {
        var verdict = WorktreeRules.Judge(Merged() with { Done = true });

        Assert.Equal(WorktreeDecision.Removable, verdict.Decision);
        Assert.Empty(verdict.Reasons);
    }

    [Fact, Trait("Lane", "unit")]
    public void With_the_switch_on_a_gate_tree_of_a_merged_pull_request_stays_removable()
    {
        var gate = new WorktreeFacts { Path = "/gates/7/tree", GatePr = 7, PrState = PrState.Merged, HeadMerged = true, KeepBranchTrees = true };

        var verdict = WorktreeRules.Judge(gate);

        Assert.Equal(WorktreeDecision.Removable, verdict.Decision);
        Assert.Empty(verdict.Reasons);
    }

    [Fact, Trait("Lane", "unit")]
    public void With_the_switch_off_the_merged_branch_tree_is_removable_as_before()
    {
        var verdict = WorktreeRules.Judge(Merged() with { KeepBranchTrees = false });

        Assert.Equal(WorktreeDecision.Removable, verdict.Decision);
        Assert.Empty(verdict.Reasons);
    }

    private static string Stamp(int minutes) => A.At(minutes).ToString("O", CultureInfo.InvariantCulture);

    // The shared checkout and the tree of pull request 7's branch "feat", merged at minute 90, untouched since minute 60.
    private async Task<SweepOutcome> Sweep(string move, string remove)
    {
        _ = _world.Runner
            .When("git fetch", string.Empty)
            .When("rev-parse --verify --quiet origin/main", "mainsha\n")
            .When("worktree list --porcelain", "worktree /work\nHEAD aaaaaaa\nbranch refs/heads/main\n\nworktree " + Lane + "\nHEAD bbbbbbb\nbranch refs/heads/feat\n")
            .When("gh pr list", "[{\"number\":7,\"state\":\"MERGED\",\"headRefName\":\"feat\",\"headRefOid\":\"bbbbbbb\",\"mergedAt\":\"" + Stamp(90) + "\"}]")
            .When("--not origin/main", "0\n")
            .When("--not --remotes", "0\n")
            .When("status --porcelain", string.Empty)
            .When("rev-parse --show-toplevel", request => new CommandResult(0, request.Cwd + "\n", string.Empty, TimedOut: false))
            .When("worktree move", string.Empty, move.Length == 0 ? 0 : 1)
            .When("worktree remove", string.Empty, remove.Length == 0 ? 0 : 1)
            .When("worktree prune", string.Empty);
        _world.WorktreeFiles.Touch(Lane, A.At(60));
        await _world.Ready();
        var swept = await _world.Sweeper.Sweep(new TeamConfig("t", "/work", ["api"], "meta"), WorktreeScope.All, SweepMode.Remove, "sweep", CancellationToken.None);
        Assert.True(swept.IsSuccess);
        return swept.Value;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_removal_moves_the_tree_aside_before_it_removes_it()
    {
        var outcome = await Sweep(move: string.Empty, remove: string.Empty);

        Assert.Contains(outcome.Removed, r => string.Equals(r.Path, Lane, StringComparison.Ordinal));
        var lines = _world.Runner.Lines;
        var move = lines.ToList().FindIndex(l => l.Contains("worktree move " + Lane + " " + Moved, StringComparison.Ordinal));
        var remove = lines.ToList().FindIndex(l => l.Contains("worktree remove " + Moved, StringComparison.Ordinal));
        Assert.True(move >= 0, "no `git worktree move " + Lane + " " + Moved + "` was run");
        Assert.True(remove > move, "`git worktree remove " + Moved + "` did not follow the move");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_refused_remove_keeps_the_tree_and_says_where_it_was_left()
    {
        var outcome = await Sweep(move: string.Empty, remove: "refused");

        var kept = Assert.Single(outcome.Kept, r => string.Equals(r.Path, Lane, StringComparison.Ordinal));
        Assert.Contains(kept.Reasons, r => r.StartsWith("git refused to remove it: ", StringComparison.Ordinal) && r.EndsWith("(left at " + Moved + ")", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_refused_move_keeps_the_tree_whole_and_runs_no_remove()
    {
        var outcome = await Sweep(move: "refused", remove: string.Empty);

        _ = Assert.Single(outcome.Kept, r => string.Equals(r.Path, Lane, StringComparison.Ordinal));
        Assert.Contains(_world.Runner.Lines, l => l.Contains("worktree move " + Lane + " " + Moved, StringComparison.Ordinal));
        Assert.DoesNotContain(_world.Runner.Lines, l => l.Contains("worktree remove", StringComparison.Ordinal));
    }
}
