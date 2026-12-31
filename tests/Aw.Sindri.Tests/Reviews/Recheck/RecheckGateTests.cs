using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Core.Reviews.Recheck;
using Aw.Sindri.Features.Recheck;
using Aw.Sindri.Testing.Recheck;

namespace Aw.Sindri.Tests.Reviews.Recheck;

/// <summary>
/// The fence around the one decision writer's append (issue 5222, PR 14, TP-39): only the current token records, a moved target
/// or a changed or hands-off card records nothing, the slot is claimed before the append, and an accepted step's holds reach
/// the recorded decision.
/// </summary>
public sealed class RecheckGateTests
{
    private static readonly RecheckKey _key = RecheckKey.Pull(4242, 7);
    private static readonly BoardCardId _card = BoardCardId.From("crd_1");
    private static readonly TargetSnapshot _target = new(new string('b', 40), new string('c', 40), new string('a', 40), new string('d', 64), "scope-1", 1);
    private static readonly DateTimeOffset _at = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static ReadinessDecision Decision() =>
        new("in-1", 4242, 7, _target.BaseTip, _target.MergeBase, _target.Head, _target.DiffDigest, 1, Ready: true, [], "obs-1", BotVerdict: null, _at);

    private static BoardCardRow Card(long version = 3, bool handsOff = false) =>
        new(_card, BoardId.From("brd_1"), "review", "Card", IssueKey: null, PrimaryPr: "https://github.com/acme/widgets/pull/7", handsOff, version, _at);

    // A slot whose generation-1 read is collecting, as the worker leaves it before it asks to record.
    private static (FakeRecheckSlots Slots, FakeRecheckCards Cards, FakeReadinessDecisions Decisions, RecheckGate Gate, RecheckSlot Collecting) Build()
    {
        var offered = RecheckFencing.Offer(RecheckSlot.Empty(_key), new RecheckDelivery(_key, RecheckDeliveryId.From("dlv-1"), RecheckSource.Event, CardVersion: null));
        var collecting = RecheckFencing.Begin(offered.Slot, offered.Next!).Slot;
        var slots = new FakeRecheckSlots();
        slots.Seed(collecting);
        var cards = new FakeRecheckCards();
        cards.Put(Card());
        return (slots, cards, new FakeReadinessDecisions(), new RecheckGate(slots, cards), collecting);
    }

    private static RecheckGuard Guard(long generation = 1, TargetSnapshot? before = null, long cardVersion = 3) =>
        new(new RecheckFence(_key, generation), before ?? _target, new RecheckCardBinding(_card, cardVersion));

    private static async Task<RecheckSlot> Stored(FakeRecheckSlots slots) => (await slots.Read(_key, CancellationToken.None)).Value;

    // TP-39
    [Fact, Trait("Lane", "unit")]
    public async Task The_current_token_records_once_and_the_slot_goes_idle()
    {
        var (slots, _, decisions, gate, _) = Build();

        var result = await gate.Append(Guard(), _target, Decision(), decisions, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.Recorded.Value);
        _ = Assert.Single(decisions.Records);
        Assert.Equal(RecheckPhase.Idle, (await Stored(slots)).Phase);
    }

    // Review of #5390: the TARGET-UNKNOWN hold lives on the step until the gate merges it
    [Fact, Trait("Lane", "unit")]
    public async Task An_accepted_steps_holds_reach_the_recorded_decision()
    {
        var (_, _, decisions, gate, _) = Build();
        var unknown = _target with { DiffDigest = null };

        var result = await gate.Append(Guard(before: unknown), unknown, Decision(), decisions, CancellationToken.None);

        var recorded = Assert.Single(decisions.Records);
        Assert.False(recorded.Ready);
        Assert.Contains(recorded.Holds, h => h.Code == "TARGET-UNKNOWN");
        Assert.Equal(recorded, result.Value.Decision);
    }

    // Review of #5390 (forge): a merged step hold changes the decision, so it must change the input digest too
    [Fact, Trait("Lane", "unit")]
    public async Task A_merged_hold_is_recorded_even_when_the_unmerged_input_was_recorded_first()
    {
        var (_, _, decisions, gate, _) = Build();
        _ = await decisions.Append(Decision(), CancellationToken.None);
        var unknown = _target with { DiffDigest = null };

        var result = await gate.Append(Guard(before: unknown), unknown, Decision(), decisions, CancellationToken.None);

        Assert.True(result.Value.Recorded.Value);
        Assert.Equal(2, decisions.Records.Count);
        Assert.Contains(decisions.Records[^1].Holds, h => h.Code == "TARGET-UNKNOWN");
        Assert.NotEqual(Decision().InputDigest, decisions.Records[^1].InputDigest, StringComparer.Ordinal);
    }

    // Review of #5390 (scope a): records can land out of order, so each fenced record carries its generation
    [Fact, Trait("Lane", "unit")]
    public async Task The_recorded_decision_carries_the_fence_generation()
    {
        var (_, _, decisions, gate, _) = Build();

        _ = await gate.Append(Guard(), _target, Decision(), decisions, CancellationToken.None);

        Assert.Equal(1L, Assert.Single(decisions.Records).Generation);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stale_token_records_nothing()
    {
        var (_, _, decisions, gate, _) = Build();

        var result = await gate.Append(Guard(generation: 0), _target, Decision(), decisions, CancellationToken.None);

        Assert.Equal(SindriErrors.RecheckStale.Code, result.Error.Code);
        Assert.Empty(decisions.Records);
    }

    // TP-38 at the writer
    [Fact, Trait("Lane", "unit")]
    public async Task A_moved_target_records_nothing_and_stores_the_fresh_read()
    {
        var (slots, _, decisions, gate, _) = Build();

        var result = await gate.Append(Guard(), _target with { Head = new string('e', 40) }, Decision(), decisions, CancellationToken.None);

        Assert.Equal(SindriErrors.RecheckTargetMoved.Code, result.Error.Code);
        Assert.Empty(decisions.Records);
        var stored = await Stored(slots);
        Assert.Equal((2L, RecheckPhase.Pending), (stored.Generation, stored.Phase));
    }

    // TP-39: the card binding is checked inside the append, from the committed record
    [Theory, Trait("Lane", "unit")]
    [InlineData("moved")]
    [InlineData("hands-off")]
    [InlineData("gone")]
    public async Task A_changed_card_records_nothing_and_invalidates_the_key(string change)
    {
        var (slots, cards, decisions, gate, _) = Build();
        if (change == "moved")
        {
            cards.Put(Card(version: 4));
        }
        else if (change == "hands-off")
        {
            cards.Put(Card(handsOff: true));
        }
        else
        {
            cards.Remove(_card);
        }

        var result = await gate.Append(Guard(), _target, Decision(), decisions, CancellationToken.None);

        Assert.Equal(SindriErrors.RecheckCardChanged.Code, result.Error.Code);
        Assert.Empty(decisions.Records);
        var stored = await Stored(slots);
        Assert.Equal((2L, RecheckPhase.Idle), (stored.Generation, stored.Phase));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_slot_another_writer_changed_first_records_nothing()
    {
        var (slots, _, decisions, gate, collecting) = Build();
        slots.RaceWith = RecheckFencing.Invalidate(collecting);

        var result = await gate.Append(Guard(), _target, Decision(), decisions, CancellationToken.None);

        Assert.Equal(SindriErrors.RecheckSlotRace.Code, result.Error.Code);
        Assert.Empty(decisions.Records);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_read_with_no_card_skips_the_card_check()
    {
        var (_, cards, decisions, gate, _) = Build();
        cards.Remove(_card);

        var result = await gate.Append(Guard() with { Card = null }, _target, Decision(), decisions, CancellationToken.None);

        Assert.True(result.IsSuccess);
        _ = Assert.Single(decisions.Records);
    }
}
