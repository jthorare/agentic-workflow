using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Features.HomeWake;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.HomeWake;

/// <summary>
/// The 'home-wake' sweep (home spec §5.3, #3030): a snooze that is due wakes once, one that is not due stays, an 'unless replied' row with a reply clears once
/// (through <see cref="HomeRevive"/>), and a second sweep writes nothing new.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class HomeWakeServiceTests
{
    private const string Pr = "gh:review:jthorare/agentic-workflow#3120";

    private readonly SliceHarness _h = new();
    private readonly InMemoryHomeView _view = new();
    private readonly FakeActivity _activity = new();
    private readonly HomeWakeService _service;
    private LeaseGrant? _grant;
    private long _projected;

    public HomeWakeServiceTests()
    {
        _service = new HomeWakeService(_view, _activity, new HomeRowWriter(_h.Store, _h.Events), _h.Clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Wake_service_wakes_a_due_snooze_once()
    {
        Snooze(Pr, until: _h.Clock.GetUtcNow().AddMinutes(30), unlessReplied: false);
        _h.Clock.Advance(TimeSpan.FromMinutes(31));

        var first = await Sweep();
        var second = await Sweep();

        var woke = Assert.Single(await Events());
        Assert.Equal(EventTypes.HomeRowWoke, woke.Envelope.Type);
        Assert.Equal(new HomeRowWoke(HomeRowId.From(Pr), Version: 3), _h.Events.Payload<HomeRowWoke>(woke).Value);
        Assert.False(first.Value.Idle);
        Assert.True(second.Value.Idle);
        Assert.Equal(HomeState.Open, (await _view.Get(HomeRowId.From(Pr), Token)).Value!.State);
    }

    [Fact]
    public async Task A_snooze_that_is_not_due_stays_snoozed_and_writes_nothing()
    {
        Snooze(Pr, until: _h.Clock.GetUtcNow().AddHours(2), unlessReplied: false);
        _h.Clock.Advance(TimeSpan.FromMinutes(5));

        var pass = await Sweep();

        Assert.True(pass.Value.Idle);
        Assert.Empty(await Events());
        Assert.Equal(HomeState.Snoozed, (await _view.Get(HomeRowId.From(Pr), Token)).Value!.State);
    }

    [Fact]
    public async Task An_unless_replied_row_with_a_reply_clears_once_before_its_time()
    {
        var snoozedAt = _h.Clock.GetUtcNow();
        Snooze(Pr, until: snoozedAt.AddHours(4), unlessReplied: true);
        _h.Clock.Advance(TimeSpan.FromMinutes(10));
        _activity.Reply = new HomeActivity(HomeActivityKind.SessionAsking, snoozedAt.AddMinutes(5), AddressedToOwner: true, HeadSha: null);

        _ = await Sweep();
        var second = await Sweep();

        var cleared = Assert.Single(await Events());
        Assert.Equal(EventTypes.HomeRowCleared, cleared.Envelope.Type);
        Assert.Equal(HomeRowId.From(Pr), _h.Events.Payload<HomeRowCleared>(cleared).Value.Id);
        Assert.True(second.Value.Idle);
        Assert.Null((await _view.Get(HomeRowId.From(Pr), Token)).Value);
    }

    [Fact]
    public async Task A_reply_does_not_clear_a_row_snoozed_without_unless_replied()
    {
        var snoozedAt = _h.Clock.GetUtcNow();
        Snooze(Pr, until: snoozedAt.AddHours(4), unlessReplied: false);
        _h.Clock.Advance(TimeSpan.FromMinutes(10));
        _activity.Reply = new HomeActivity(HomeActivityKind.SessionAsking, snoozedAt.AddMinutes(5), AddressedToOwner: true, HeadSha: null);

        var pass = await Sweep();

        Assert.True(pass.Value.Idle);
        Assert.Empty(await Events());
    }

    private void Snooze(string id, DateTimeOffset until, bool unlessReplied) =>
        _view.Put(HomeRowSamples.Row(id, state: HomeState.Snoozed) with { Version = 2, SnoozeUntil = until, SnoozedAt = _h.Clock.GetUtcNow(), SnoozeUnlessReplied = unlessReplied });

    // One pass, then the projector's fold of what it wrote (the real view folds the same events).
    private async Task<Result<ScheduledResult>> Sweep()
    {
        _grant ??= await _h.HoldLease();
        var result = await _service.Run(new ScheduledRun(_grant, _h.Clock.GetUtcNow()), Token);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        foreach (var recorded in await Events(after: _projected))
        {
            await Fold(recorded);
            _projected = recorded.Sequence;
        }

        _h.Clock.Advance(TimeSpan.FromMinutes(1));
        return result;
    }

    private async Task Fold(LedgerEvent recorded)
    {
        if (recorded.Envelope.Type == EventTypes.HomeRowWoke)
        {
            var woke = _h.Events.Payload<HomeRowWoke>(recorded).Value;
            var row = (await _view.Get(woke.Id, Token)).Value!;
            _view.Put(row with { Version = woke.Version, State = HomeState.Open, SnoozeUntil = null, SnoozedAt = null, SnoozeUnlessReplied = false });
        }
        else if (recorded.Envelope.Type == EventTypes.HomeRowCleared)
        {
            _view.Remove(_h.Events.Payload<HomeRowCleared>(recorded).Value.Id);
        }
    }

    private async Task<IReadOnlyList<LedgerEvent>> Events(long after = 0) =>
        [.. (await _h.Store.ReadAfter(after, 1000, Token)).Value.Where(static e => e.Envelope.Type.StartsWith("home.", StringComparison.Ordinal))];

    private sealed class FakeActivity : IHomeActivityReader
    {
        public HomeActivity? Reply { get; set; }

        public ValueTask<Result<HomeActivity>> Latest(HomeRow row, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<HomeActivity>>(Reply ?? new HomeActivity(HomeActivityKind.None, DateTimeOffset.MinValue, AddressedToOwner: false, HeadSha: null));
    }
}
