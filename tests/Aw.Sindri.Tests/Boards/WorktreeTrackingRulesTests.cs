using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>When a registered worktree needs its event, which rows are gone, and which open PR a worktree binds to (issue 5328): never a fork's, never one whose head repo is unknown.</summary>
[Lane(TestLane.Unit)]
public sealed class WorktreeTrackingRulesTests
{
    private const string Repo = "Acme/api";

    private static WorktreeRow Row(string id = "a", string? pr = null, bool reclaimable = false) =>
        new(A.Worktree(id), Repo, "/w/" + id, "feat/x", Session: null, Card: null, pr, reclaimable, KnownInstants.Epoch);

    private static OpenPrHead Pr(int number, string? headRepo = "acme/api", string? headRef = "feat/x", string repo = "acme/api") => new(repo, number, headRepo, headRef);

    [Fact]
    public void A_worktree_needs_tracking_without_a_row_or_with_the_row_of_an_earlier_tree()
    {
        Assert.True(WorktreeTrackingRules.NeedsTracking(KnownInstants.Epoch, row: null));
        Assert.True(WorktreeTrackingRules.NeedsTracking(KnownInstants.Epoch.AddMinutes(1), Row()));
        Assert.False(WorktreeTrackingRules.NeedsTracking(KnownInstants.Epoch, Row()));
        Assert.False(WorktreeTrackingRules.NeedsTracking(KnownInstants.Epoch.AddMinutes(-1), Row()));
    }

    [Fact]
    public void Rows_the_registry_lost_are_gone_but_a_registry_that_cannot_be_read_names_none()
    {
        WorktreeRow[] rows = [Row("a"), Row("b")];

        var gone = WorktreeTrackingRules.Gone(rows, new HashSet<string>([A.Worktree("a").Value], StringComparer.Ordinal));

        Assert.Equal(A.Worktree("b"), Assert.Single(gone).Id);
        Assert.Equal(rows, WorktreeTrackingRules.Gone(rows, new HashSet<string>(StringComparer.Ordinal)));   // the last tree was removed
        Assert.Empty(WorktreeTrackingRules.Gone(rows, registered: null));
    }

    [Fact]
    public void The_open_pr_of_the_branch_in_the_same_repo_binds()
        => Assert.Equal("acme/api#7", WorktreeTrackingRules.PrFor(Row(), [Pr(6, headRef: "feat/other"), Pr(7)]));

    [Fact]
    public void A_fork_an_unknown_head_repo_another_repo_and_another_branch_never_bind()
    {
        OpenPrHead[] open = [Pr(1, headRepo: "stranger/api"), Pr(2, headRepo: null), Pr(3, repo: "acme/web", headRepo: "acme/web"), Pr(4, headRef: "Feat/X"), Pr(5, headRef: null)];

        Assert.Null(WorktreeTrackingRules.PrFor(Row(), open));
    }

    [Fact]
    public void A_worktree_keeps_its_pr_while_that_is_open_and_takes_the_next_one_after()
    {
        Assert.Null(WorktreeTrackingRules.PrFor(Row(pr: "acme/api#7"), [Pr(7), Pr(9)]));
        Assert.Equal("acme/api#9", WorktreeTrackingRules.PrFor(Row(pr: "acme/api#7", reclaimable: true), [Pr(8), Pr(9)]));
        Assert.Null(WorktreeTrackingRules.PrFor(Row(pr: "acme/api#7", reclaimable: true), []));
    }

    [Fact]
    public void A_reclaimable_worktree_whose_pr_is_open_again_binds_to_it_again()
        => Assert.Equal("acme/api#7", WorktreeTrackingRules.PrFor(Row(pr: "acme/api#7", reclaimable: true), [Pr(7), Pr(9)]));
}
