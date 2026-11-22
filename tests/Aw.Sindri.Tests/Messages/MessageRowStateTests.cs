using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Features;
using Aw.Sindri.Features.MessageRowState;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Messages;

/// <summary>
/// M1h (messages spec §7.2 "Done and return", §9.4, W9, decision 13): Done and plain snooze on a Messages row append Home's own row events at the row's
/// version + 1 (no route reaches them until Home's A2 maps its done and snooze routes onto these services); a new DM brings a Done row back, a reaction does
/// not; a snooze wakes at its time, or early on a new DM.
/// </summary>
public sealed class MessageRowStateTests
{
    private const string Sam = "slack:dm:T0HARBOR/D0SAM";

    private readonly SliceHarness _harness = new();
    private readonly InMemoryHomeView _view = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task Done_appends_home_row_done_at_the_next_version()
    {
        await Hold();
        _view.Put(SamRow(HomeState.Open, version: 3));

        var done = await Done().Done(HomeRowId.From(Sam), Cancel);

        Assert.True(done.IsSuccess);
        var recorded = Assert.Single(await Events());
        Assert.Equal(EventTypes.HomeRowDone, recorded.Envelope.Type);
        Assert.Equal("home.row.done:slack:dm:T0HARBOR/D0SAM:v4", recorded.IdempotencyKey);
        Assert.Equal((Sam, 4L), (Payload<HomeRowDone>(recorded).Id.Value, Payload<HomeRowDone>(recorded).Version));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_done_dm_returns_on_a_new_dm_and_not_on_a_reaction()
    {
        await Hold();
        _view.Put(SamRow(HomeState.Done, version: 4));

        var reaction = await Done().Revive(HomeRowId.From(Sam), MessageAddress.ReactionToMine, Cancel);
        var dm = await Done().Revive(HomeRowId.From(Sam), MessageAddress.DirectMessage, Cancel);

        Assert.True(reaction.IsSuccess);
        Assert.False(reaction.Value);
        Assert.True(dm.IsSuccess);
        Assert.True(dm.Value);
        var recorded = Assert.Single(await Events());
        Assert.Equal(EventTypes.HomeRowRevived, recorded.Envelope.Type);
        Assert.Equal(5L, Payload<HomeRowRevived>(recorded).Version);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Snooze_wakes_at_its_time_and_not_before()
    {
        await Hold();
        _view.Put(SamRow(HomeState.Open, version: 2));
        var until = _harness.Clock.GetUtcNow().AddHours(1);

        var snoozed = await Snooze().Snooze(HomeRowId.From(Sam), until, Cancel);
        _view.Put(SamRow(HomeState.Snoozed, version: 3) with { SnoozeUntil = until });   // what Home's projection makes of the event
        var early = await Snooze().Wake(HomeRowId.From(Sam), address: null, Cancel);
        _harness.Clock.Advance(TimeSpan.FromHours(1));
        var due = await Snooze().Wake(HomeRowId.From(Sam), address: null, Cancel);

        Assert.True(snoozed.IsSuccess);
        Assert.False(early.Value);
        Assert.True(due.Value);
        var recorded = await Events();
        Assert.Equal([EventTypes.HomeRowSnoozed, EventTypes.HomeRowWoke], recorded.Select(static e => e.Envelope.Type), StringComparer.Ordinal);
        Assert.Equal((until, false), (Payload<HomeRowSnoozed>(recorded[0]).Until, Payload<HomeRowSnoozed>(recorded[0]).UnlessReplied));
        Assert.Equal(4L, Payload<HomeRowWoke>(recorded[1]).Version);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_snoozed_dm_wakes_early_on_a_new_dm()
    {
        await Hold();
        _view.Put(SamRow(HomeState.Snoozed, version: 3) with { SnoozeUntil = _harness.Clock.GetUtcNow().AddDays(2) });

        var woke = await Snooze().Wake(HomeRowId.From(Sam), MessageAddress.DirectMessage, Cancel);

        Assert.True(woke.Value);
        Assert.Equal(EventTypes.HomeRowWoke, Assert.Single(await Events()).Envelope.Type);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(-1)]
    [InlineData(366 * 24)]
    public async Task A_snooze_in_the_past_or_over_a_year_is_refused(int hours)
    {
        await Hold();
        _view.Put(SamRow(HomeState.Open, version: 1));

        var refused = await Snooze().Snooze(HomeRowId.From(Sam), _harness.Clock.GetUtcNow().AddHours(hours), Cancel);

        Assert.True(refused.IsError);
        Assert.Equal("SND-MSG-013", refused.Error.Code);
        Assert.Empty(await Events());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_home_row_that_is_not_a_messages_row_is_refused()
    {
        await Hold();
        _view.Put(HomeRowSamples.Row());

        var refused = await Done().Done(HomeRowId.From("gh:pr:jthorare/agentic-workflow#3120"), Cancel);

        Assert.True(refused.IsError);
        Assert.Equal("SND-CLI-003", refused.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_needs_reply_list_drops_a_done_or_snoozed_row_and_keeps_an_open_one()
    {
        var open = new ThreadRow(Sam, ConversationKind.Dm, "D0SAM", new MessageTs("1767776520.000100")) { Members = 2, Mine = MineReason.DirectMessage };
        var lee = open with { Key = "slack:dm:T0HARBOR/D0LEE", Conversation = "D0LEE" };
        var kim = open with { Key = "slack:dm:T0HARBOR/D0KIM", Conversation = "D0KIM" };
        _view.Put(SamRow(HomeState.Done, version: 2));
        _view.Put(SamRow(HomeState.Snoozed, version: 2) with { Id = HomeRowId.From(lee.Key) });

        var marked = await new MessageRowStates(_view).Mark([open, lee, kim], Cancel);

        Assert.Equal([true, false, false], marked.Select(static r => r.Done));
        Assert.Equal([false, true, false], marked.Select(static r => r.Snoozed));
        Assert.Equal(["slack:dm:T0HARBOR/D0KIM"], marked.Where(MessageTriage.NeedsReply).Select(static r => r.Key), StringComparer.Ordinal);
    }

    private static HomeRow SamRow(HomeState state, long version) =>
        HomeRowSamples.Row(Sam, state: state) with { Version = version, Kind = HomeKind.Dm };

    private DoneMessageRow Done() => new(Writes());

    private SnoozeMessageRow Snooze() => new(Writes(), _harness.Clock);

    private HomeRowWrites Writes() => new(_view, _harness.Store, _harness.Held, _harness.Events);

    private async Task Hold() => _ = await _harness.HoldLease();

    private async Task<IReadOnlyList<LedgerEvent>> Events() => (await _harness.Store.ReadAfter(0, 50, Cancel)).Value;

    private T Payload<T>(LedgerEvent recorded) => _harness.Events.Payload<T>(recorded).Value;
}
