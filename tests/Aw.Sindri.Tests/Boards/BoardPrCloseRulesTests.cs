using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Which worktrees a closed PR releases (D14, CSO-M1): the bound ones, else same-repo worktrees on the head branch, never for a fork.</summary>
public sealed class BoardPrCloseRulesTests
{
    private const string Pr = "jthorare/agentic-workflow#42";

    /// <summary>The worktree manager's id for a one-letter test name: 'wt_' and 12 hex digits.</summary>
    private static string Wt(string name) => "wt_00000000000" + name;

    private static WorktreeRow Tree(string id, string? pr, string branch = "feat/42", bool reclaimable = false) =>
        new(WorktreeId.From(Wt(id)), BoardPulls.Repo, "/w/" + id, branch, Session: null, Card: null, pr, reclaimable, KnownInstants.Epoch);

    [Fact, Trait("Lane", "unit")]
    public void A_bound_worktree_is_released_by_binding()
    {
        var closed = BoardPrCloseRules.Decide("JThorare/Agentic-Workflow#42", merged: true, headRepo: null, headRef: null, [Tree("a", Pr), Tree("b", "jthorare/agentic-workflow#43")]);

        Assert.NotNull(closed);
        Assert.Equal((Pr, BoardPrCloseReason.Binding), (closed.Pr, closed.Reason));
        Assert.Equal([Wt("a")], closed.Worktrees.Select(static w => w.Value), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void With_no_binding_only_a_same_repo_head_releases_the_worktree_on_its_branch()
    {
        WorktreeRow[] tracked = [Tree("a", pr: null), Tree("b", pr: null, branch: "other")];

        var same = BoardPrCloseRules.Decide(Pr, merged: true, BoardPulls.Repo, "feat/42", tracked);
        var fork = BoardPrCloseRules.Decide(Pr, merged: true, "stranger/agentic-workflow", "feat/42", tracked);
        var unknown = BoardPrCloseRules.Decide(Pr, merged: null, headRepo: null, headRef: null, tracked);

        Assert.Equal((BoardPrCloseReason.SameRepo, Wt("a")), (same!.Reason, Assert.Single(same.Worktrees).Value));
        Assert.Null(fork);
        Assert.Null(unknown);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_reclaimable_worktree_or_a_bad_name_releases_nothing()
    {
        Assert.Null(BoardPrCloseRules.Decide(Pr, merged: true, headRepo: null, headRef: null, [Tree("a", Pr, reclaimable: true)]));
        Assert.Null(BoardPrCloseRules.Decide("not-a-pr", merged: true, headRepo: null, headRef: null, [Tree("a", Pr)]));
    }
}
