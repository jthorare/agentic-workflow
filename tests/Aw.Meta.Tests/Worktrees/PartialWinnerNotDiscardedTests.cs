using Aw.Meta.Core.Ports;
using Aw.Meta.Core.Worktrees;

namespace Aw.Meta.Tests.Worktrees;

/// <summary>
/// Issue 5960: a bugfix run that ends partial settles on a candidate that does not "resolve". Its tree holds the pull request's
/// commit, so a `--discarded` sweep must not call it a losing candidate.
/// </summary>
public sealed class PartialWinnerNotDiscardedTests
{
    private static readonly WorktreeEntry _tree = new("/wt/gh-9-a1", "sha-c1", "bugfix/gh-9-a1", IsMain: false, Locked: false, LockReason: null, Prunable: false);

    [Fact, Trait("Lane", "unit")]
    public void The_candidate_a_partial_run_settled_on_is_not_discarded()
    {
        IReadOnlyList<BugfixCandidate> rows = [Row(settledOn: "c1")];

        Assert.Null(DiscardedCandidates.Match(_tree, rows));
        Assert.Equal("the bugfix run settled on candidate c1", DiscardedCandidates.WhyNot(_tree, rows));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_candidate_of_a_finished_run_that_settled_on_another_or_none_is_discarded()
    {
        Assert.NotNull(DiscardedCandidates.Match(_tree, [Row(settledOn: "c2")]));
        Assert.NotNull(DiscardedCandidates.Match(_tree, [Row(settledOn: null)]));
    }

    private static BugfixCandidate Row(string? settledOn) =>
        new("gh-9", "c1", "/wt/gh-9-a1", "bugfix/gh-9-a1", "sha-c1", Evaluated: true, Resolves: false, Finished: true, settledOn);
}
