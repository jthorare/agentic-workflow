using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Features.SnoozeHomeRow;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.HomeRoutes;

namespace Aw.Sindri.Tests.SnoozeHomeRow;

/// <summary>Snooze on a Home row (home spec §5.3, §10, #3030): a stale version is SND-HOME-003 and writes nothing, a preset or typed time appends 'home.row.snoozed', a bad time is SND-HOME-007 or 008, a session is refused.</summary>
public sealed class SnoozeHomeRowTests
{
    private const string Pr = "gh:review:jthorare/agentic-workflow#3120";

    private readonly SliceHarness _h = new();
    private readonly InMemoryHomeView _view = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private SnoozeHomeRowService Service() => new(_view, new HomeOwnerWriter(_h.Store, _h.Events, _h.Held), _h.Callers, _h.Clock);

    [Fact, Trait("Lane", "unit")]
    public async Task SnoozeHomeRow_stale_version_is_refused_and_writes_nothing()
    {
        _view.Put(HomeFixture.Row(Pr, position: 1) with { Version = 3 });
        _ = await _h.HoldLease();
        using var human = _h.Callers.Enter(A.Caller().Human().Build());

        var answer = await Service().Handle(new SnoozeHomeRowRequest(HomeRowId.From(Pr), Version: 2, Until: null, Preset: "tomorrow", UnlessReplied: false), Token);

        Assert.Equal("SND-HOME-003", answer.Error.Code);
        Assert.Contains("3", answer.Error.Message, StringComparison.Ordinal);   // the current version rides along
        Assert.Empty(await HomeEvents());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task SnoozeHomeRow_preset_tomorrow_appends_snoozed_with_the_parsed_until()
    {
        _view.Put(HomeFixture.Row(Pr, position: 1) with { Version = 3 });
        _ = await _h.HoldLease();
        using var human = _h.Callers.Enter(A.Caller().Human().Build());
        var expected = HomeSnoozeWhen.Preset("tomorrow", _h.Clock).Value;

        var answer = await Service().Handle(new SnoozeHomeRowRequest(HomeRowId.From(Pr), Version: 3, Until: null, Preset: "tomorrow", UnlessReplied: true), Token);

        Assert.True(answer.IsSuccess, answer.IsError ? answer.Error.Message : null);
        Assert.Equal((4L, HomeState.Snoozed, (DateTimeOffset?)expected), (answer.Value.Row.Version, answer.Value.Row.State, answer.Value.Row.SnoozeUntil));
        var recorded = Assert.Single(await HomeEvents());
        Assert.Equal(EventTypes.HomeRowSnoozed, recorded.Envelope.Type);
        Assert.Equal(new HomeRowSnoozed(HomeRowId.From(Pr), Version: 4, expected, UnlessReplied: true), _h.Events.Payload<HomeRowSnoozed>(recorded).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task SnoozeHomeRow_typed_time_over_400_days_is_SND_HOME_008_and_writes_nothing()
    {
        _view.Put(HomeFixture.Row(Pr, position: 1));
        _ = await _h.HoldLease();
        using var human = _h.Callers.Enter(A.Caller().Human().Build());

        var answer = await Service().Handle(new SnoozeHomeRowRequest(HomeRowId.From(Pr), Version: 1, Until: "in 400d", Preset: null, UnlessReplied: false), Token);

        Assert.Equal("SND-HOME-008", answer.Error.Code);
        Assert.Empty(await HomeEvents());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task SnoozeHomeRow_unreadable_text_is_SND_HOME_007_and_writes_nothing()
    {
        _view.Put(HomeFixture.Row(Pr, position: 1));
        _ = await _h.HoldLease();
        using var human = _h.Callers.Enter(A.Caller().Human().Build());

        var answer = await Service().Handle(new SnoozeHomeRowRequest(HomeRowId.From(Pr), Version: 1, Until: "whenever", Preset: null, UnlessReplied: false), Token);

        Assert.Equal("SND-HOME-007", answer.Error.Code);
        Assert.Empty(await HomeEvents());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task SnoozeHomeRow_by_a_session_is_refused_and_writes_nothing()
    {
        _view.Put(HomeFixture.Row(Pr, position: 1));
        _ = await _h.HoldLease();
        using var session = _h.Callers.Enter(A.Caller().Session().Build());

        var answer = await Service().Handle(new SnoozeHomeRowRequest(HomeRowId.From(Pr), Version: 1, Until: null, Preset: "tomorrow", UnlessReplied: false), Token);

        Assert.Equal("SND-AUTH-002", answer.Error.Code);
        Assert.Empty(await HomeEvents());
    }

    private async Task<IReadOnlyList<LedgerEvent>> HomeEvents() =>
        [.. (await _h.Store.ReadAfter(0, 1000, Token)).Value.Where(static e => e.Envelope.Type.StartsWith("home.", StringComparison.Ordinal))];
}
