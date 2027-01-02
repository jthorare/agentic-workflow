using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The open-PR radar's buckets (D14): conflicts, failing CI, ready to merge, review waiting and stale, a draft never.</summary>
public sealed class BoardRadarRulesTests
{
    private static readonly TimeSpan _stale = TimeSpan.FromHours(24);
    private static readonly DateTimeOffset _at = KnownInstants.Epoch;

    [Fact, Trait("Lane", "unit")]
    public void An_approved_pr_with_green_or_unknown_ci_is_ready_to_merge_at_once()
    {
        var pull = BoardPulls.Open(1, updatedAt: _at).Approved();

        Assert.Equal(BoardRadar.ReadyMerge, BoardRadarRules.Bucket(pull, ReviewCi.Pass, _stale, _at));
        Assert.Equal(BoardRadar.ReadyMerge, BoardRadarRules.Bucket(pull, ci: null, _stale, _at));   // CI unknown doesn't hold it back
        Assert.Null(BoardRadarRules.Bucket(pull, ReviewCi.Running, _stale, _at));
        Assert.Null(BoardRadarRules.Bucket(pull, ReviewCi.Cancelled, _stale, _at));   // #6883: a check that didn't run is not a pass
    }

    [Fact, Trait("Lane", "unit")]
    public void Failing_ci_and_conflicts_count_only_once_the_pr_sat_an_hour()
    {
        var fresh = BoardPulls.Open(2, updatedAt: _at);
        var idle = _at + BoardRadarRules.Idle;

        Assert.Null(BoardRadarRules.Bucket(fresh, ReviewCi.Fail, _stale, _at + TimeSpan.FromMinutes(5)));
        Assert.Equal(BoardRadar.CiFailingIdle, BoardRadarRules.Bucket(fresh, ReviewCi.Fail, _stale, idle));
        Assert.Equal(BoardRadar.ConflictsIdle, BoardRadarRules.Bucket(fresh.Approved() with { Mergeable = false }, ReviewCi.Fail, _stale, idle));   // a conflict comes first
    }

    [Fact, Trait("Lane", "unit")]
    public void A_requested_review_waits_and_a_quiet_pr_goes_stale_and_a_draft_is_parked()
    {
        var pull = BoardPulls.Open(3, updatedAt: _at);

        Assert.Equal(BoardRadar.ReviewWaiting, BoardRadarRules.Bucket(pull with { RequestedReviewers = ["ana"] }, ReviewCi.Pass, _stale, _at + BoardRadarRules.Idle));
        Assert.Null(BoardRadarRules.Bucket(pull, ReviewCi.Pass, _stale, _at + TimeSpan.FromHours(23)));
        Assert.Equal(BoardRadar.StaleIdle, BoardRadarRules.Bucket(pull, ReviewCi.Pass, _stale, _at + _stale));
        Assert.Null(BoardRadarRules.Bucket(pull with { Draft = true }, ReviewCi.Fail, _stale, _at + TimeSpan.FromDays(9)));
    }

    [Fact, Trait("Lane", "unit")]
    public void Changes_requested_wins_over_an_approval()
    {
        var pull = BoardPulls.Open(4) with { Reviews = [new ReviewedAt("ana", BoardPulls.Sha, 0, "APPROVED"), new ReviewedAt("bo", BoardPulls.Sha, 0, "CHANGES_REQUESTED")] };

        Assert.Equal(BoardReview.ChangesRequested, BoardRadarRules.Review(pull));
        Assert.Null(BoardRadarRules.Bucket(pull, ReviewCi.Pass, _stale, _at));
    }
}
