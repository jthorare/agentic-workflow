using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews.Recheck;

namespace Aw.Sindri.Tests.Reviews.Recheck;

/// <summary>
/// The recheck generation fence (issue 5222, PR 14, TP-37 and TP-38): duplicate deliveries fold into one generation, a delivery
/// that lands mid-collection queues exactly one more read, a plan event at a card version already started never builds twice,
/// a target that moved between pages drops the result, and an old token never records.
/// </summary>
public sealed class RecheckFencingTests
{
    private static readonly RecheckKey _pull = RecheckKey.Pull(4242, 7);
    private static readonly RecheckKey _card = RecheckKey.CardPlan(BoardCardId.From("crd_1"));
    private static readonly TargetSnapshot _target = new(new string('b', 40), new string('c', 40), new string('a', 40), new string('d', 64), "scope-1", 1);

    private static RecheckDelivery Event(string id) => new(_pull, RecheckDeliveryId.From(id), RecheckSource.Event, CardVersion: null);

    private static RecheckDelivery Plan(string id, long version) => new(_card, RecheckDeliveryId.From(id), RecheckSource.PlanIntake, version);

    private static RecheckStep Read(RecheckSlot slot, RecheckFence fence, TargetSnapshot? after = null)
    {
        var begun = RecheckFencing.Begin(slot, fence);
        Assert.Equal(RecheckOutcome.Collecting, begun.Outcome);
        return RecheckFencing.Finish(begun.Slot, fence, _target, after ?? _target);
    }

    // TP-37
    [Fact, Trait("Lane", "unit")]
    public void DuplicateDeliveryOneWriter_two_events_and_a_manual_recheck_accept_one_generation()
    {
        var first = RecheckFencing.Offer(RecheckSlot.Empty(_pull), Event("dlv-1"));
        var again = RecheckFencing.Offer(first.Slot, Event("dlv-1"));
        var manual = RecheckFencing.Offer(again.Slot, new RecheckDelivery(_pull, RecheckDeliveryId.From("press-1"), RecheckSource.Manual, CardVersion: null));

        Assert.Equal(RecheckOutcome.Started, first.Outcome);
        Assert.Equal(RecheckOutcome.Duplicate, again.Outcome);
        Assert.Equal(RecheckOutcome.Joined, manual.Outcome);
        Assert.Null(again.Next);
        Assert.Null(manual.Next);
        var done = Read(manual.Slot, first.Next!);
        Assert.Equal(RecheckOutcome.Accepted, done.Outcome);
        Assert.Null(done.Next);
        Assert.Equal(RecheckPhase.Idle, done.Slot.Phase);
        Assert.Equal(1, done.Slot.Generation);
    }

    // TP-37
    [Fact, Trait("Lane", "unit")]
    public void A_delivery_during_collection_queues_exactly_one_more_read()
    {
        var first = RecheckFencing.Offer(RecheckSlot.Empty(_pull), Event("dlv-1"));
        var begun = RecheckFencing.Begin(first.Slot, first.Next!);
        var late = RecheckFencing.Offer(begun.Slot, Event("dlv-2"));
        var later = RecheckFencing.Offer(late.Slot, Event("dlv-3"));
        var lateAgain = RecheckFencing.Offer(later.Slot, Event("dlv-2"));

        Assert.Equal(RecheckOutcome.Queued, late.Outcome);
        Assert.Equal(RecheckOutcome.Queued, later.Outcome);
        Assert.Equal(RecheckOutcome.Duplicate, lateAgain.Outcome);
        var done = RecheckFencing.Finish(lateAgain.Slot, first.Next!, _target, _target);
        Assert.Equal(RecheckOutcome.Accepted, done.Outcome);
        Assert.Equal(new RecheckFence(_pull, 2), done.Next);
        Assert.Equal(RecheckPhase.Pending, done.Slot.Phase);
        Assert.False(done.Slot.MoreQueued);
        var last = Read(done.Slot, done.Next!);
        Assert.Equal(RecheckOutcome.Accepted, last.Outcome);
        Assert.Null(last.Next);
    }

    // TP-37: the plan-intake race PR 13 left open (two plan events at one card version before a draft both build)
    [Fact, Trait("Lane", "unit")]
    public void Two_plan_events_at_one_card_version_build_once()
    {
        var first = RecheckFencing.Offer(RecheckSlot.Empty(_card), Plan("plan-a", 5));
        var racing = RecheckFencing.Offer(first.Slot, Plan("plan-b", 5));
        var done = Read(racing.Slot, first.Next!);
        var replay = RecheckFencing.Offer(done.Slot, Plan("plan-c", 5));
        var older = RecheckFencing.Offer(replay.Slot, Plan("plan-d", 4));
        var newer = RecheckFencing.Offer(older.Slot, Plan("plan-e", 6));

        Assert.Equal(RecheckOutcome.Started, first.Outcome);
        Assert.Equal(RecheckOutcome.Duplicate, racing.Outcome);
        Assert.Equal(RecheckOutcome.Accepted, done.Outcome);
        Assert.Equal(RecheckOutcome.Duplicate, replay.Outcome);
        Assert.Equal(RecheckOutcome.Duplicate, older.Outcome);
        Assert.Equal(RecheckOutcome.Started, newer.Outcome);
        Assert.Equal(6, newer.Slot.CardVersion);
    }

    // TP-37
    [Fact, Trait("Lane", "unit")]
    public void A_plan_event_at_a_newer_version_while_collecting_queues_one_more_read()
    {
        var first = RecheckFencing.Offer(RecheckSlot.Empty(_card), Plan("plan-a", 5));
        var begun = RecheckFencing.Begin(first.Slot, first.Next!);
        var racing = RecheckFencing.Offer(begun.Slot, Plan("plan-b", 5));
        var newer = RecheckFencing.Offer(racing.Slot, Plan("plan-c", 6));

        Assert.Equal(RecheckOutcome.Duplicate, racing.Outcome);
        Assert.Equal(RecheckOutcome.Queued, newer.Outcome);
        Assert.Equal(6, newer.Slot.CardVersion);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_old_token_never_records()
    {
        var first = RecheckFencing.Offer(RecheckSlot.Empty(_pull), Event("dlv-1"));
        var begun = RecheckFencing.Begin(first.Slot, first.Next!);
        var paused = RecheckFencing.Invalidate(begun.Slot);

        var finished = RecheckFencing.Finish(paused, first.Next!, _target, _target);
        var restarted = RecheckFencing.Begin(paused, first.Next!);

        Assert.Equal(RecheckOutcome.Stale, finished.Outcome);
        Assert.Equal(paused, finished.Slot);
        Assert.Null(finished.Next);
        Assert.Equal(RecheckOutcome.Stale, restarted.Outcome);
        Assert.Equal(RecheckPhase.Idle, paused.Phase);
        Assert.Equal(2, paused.Generation);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_token_cannot_finish_a_read_that_never_started_collecting()
    {
        var first = RecheckFencing.Offer(RecheckSlot.Empty(_pull), Event("dlv-1"));

        var finished = RecheckFencing.Finish(first.Slot, first.Next!, _target, _target);

        Assert.Equal(RecheckOutcome.Stale, finished.Outcome);
        Assert.Equal(first.Slot, finished.Slot);
    }

    // TP-38
    [Theory, Trait("Lane", "unit")]
    [InlineData("head", "Head")]
    [InlineData("base", "BaseTip")]
    [InlineData("merge-base", "MergeBase")]
    [InlineData("diff", "DiffDigest")]
    [InlineData("scope", "ScopeDigest")]
    [InlineData("policy", "PolicyRevision")]
    public void PushBetweenPages_drops_the_result_and_schedules_a_fresh_read(string moved, string field)
    {
        var after = moved switch
        {
            "head" => _target with { Head = new string('e', 40) },
            "base" => _target with { BaseTip = new string('f', 40) },
            "merge-base" => _target with { MergeBase = new string('9', 40) },
            "diff" => _target with { DiffDigest = new string('8', 64) },
            "scope" => _target with { ScopeDigest = "scope-2" },
            _ => _target with { PolicyRevision = 2 },
        };
        var first = RecheckFencing.Offer(RecheckSlot.Empty(_pull), Event("dlv-1"));

        var done = Read(first.Slot, first.Next!, after);

        Assert.Equal(RecheckOutcome.Discarded, done.Outcome);
        Assert.Equal(new RecheckFence(_pull, 2), done.Next);
        Assert.Equal(RecheckPhase.Pending, done.Slot.Phase);
        Assert.Equal(field, Assert.Single(_target.Moved(after)));
        Assert.Empty(done.Holds);
    }

    // Review of #5390: an unknown field is a hold, never a reread loop (02 sets DiffDigest null on purpose, DIFF-UNREADABLE)
    [Theory, Trait("Lane", "unit")]
    [InlineData("diff", "DiffDigest")]
    [InlineData("merge-base", "MergeBase")]
    [InlineData("scope", "ScopeDigest")]
    public void An_unknown_field_on_both_reads_records_a_hold_and_schedules_nothing(string unknown, string field)
    {
        var target = unknown switch
        {
            "diff" => _target with { DiffDigest = null },
            "merge-base" => _target with { MergeBase = null },
            _ => _target with { ScopeDigest = null },
        };
        var first = RecheckFencing.Offer(RecheckSlot.Empty(_pull), Event("dlv-1"));
        var begun = RecheckFencing.Begin(first.Slot, first.Next!);

        var done = RecheckFencing.Finish(begun.Slot, first.Next!, target, target);

        Assert.Equal(RecheckOutcome.Accepted, done.Outcome);
        Assert.Null(done.Next);
        Assert.Equal(RecheckPhase.Idle, done.Slot.Phase);
        Assert.Equal(1, done.Slot.Generation);
        var hold = Assert.Single(done.Holds);
        Assert.Equal("TARGET-UNKNOWN", hold.Code);
        Assert.Contains(field, hold.Detail, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_field_unknown_on_one_side_only_is_a_hold_not_a_move()
    {
        var first = RecheckFencing.Offer(RecheckSlot.Empty(_pull), Event("dlv-1"));
        var begun = RecheckFencing.Begin(first.Slot, first.Next!);

        var done = RecheckFencing.Finish(begun.Slot, first.Next!, _target with { DiffDigest = null }, _target);

        Assert.Equal(RecheckOutcome.Accepted, done.Outcome);
        Assert.Null(done.Next);
        Assert.Equal("TARGET-UNKNOWN", Assert.Single(done.Holds).Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_known_field_that_moved_beside_an_unknown_one_still_reads_again()
    {
        var first = RecheckFencing.Offer(RecheckSlot.Empty(_pull), Event("dlv-1"));
        var begun = RecheckFencing.Begin(first.Slot, first.Next!);
        var before = _target with { DiffDigest = null };

        var done = RecheckFencing.Finish(begun.Slot, first.Next!, before, before with { Head = new string('e', 40) });

        Assert.Equal(RecheckOutcome.Discarded, done.Outcome);
        Assert.Equal(new RecheckFence(_pull, 2), done.Next);
        Assert.Empty(done.Holds);
    }

    [Fact, Trait("Lane", "unit")]
    public void Moved_and_unknown_are_kept_apart()
    {
        var unknown = _target with { DiffDigest = null, MergeBase = null };
        string[] fields = ["MergeBase", "DiffDigest"];

        Assert.Empty(unknown.Moved(unknown));
        Assert.Equal(fields, unknown.Unknown(unknown));
        Assert.Empty(_target.Moved(_target with { }));
        Assert.Empty(_target.Unknown(_target with { }));
    }

    // Review of #5390: a plan event must carry the card version the duplicate check needs
    [Fact, Trait("Lane", "unit")]
    public void A_plan_event_without_a_card_version_is_refused()
    {
        var versionless = new RecheckDelivery(_card, RecheckDeliveryId.From("plan-a"), RecheckSource.PlanIntake, CardVersion: null);

        _ = Assert.Throws<ArgumentException>(() => RecheckFencing.Offer(RecheckSlot.Empty(_card), versionless));
    }
}
