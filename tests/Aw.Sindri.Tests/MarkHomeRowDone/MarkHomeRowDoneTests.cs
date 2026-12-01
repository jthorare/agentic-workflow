using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Features.MarkHomeRowDone;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.HomeRoutes;

namespace Aw.Sindri.Tests.MarkHomeRowDone;

/// <summary>Done and Undo on a Home row (home spec §5.4, §8, #3031): a stale version is SND-HOME-003 and writes nothing, Done appends 'home.row.done', Undo revives within 5 s and is SND-HOME-009 after.</summary>
public sealed class MarkHomeRowDoneTests
{
    private const string Pr = "gh:review:jthorare/agentic-workflow#3120";

    private readonly SliceHarness _h = new();
    private readonly InMemoryHomeView _view = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private MarkHomeRowDoneService Service() => new(_view, new HomeOwnerWriter(_h.Store, _h.Events, _h.Held), _h.Callers, _h.Clock);

    [Fact, Trait("Lane", "unit")]
    public async Task MarkHomeRowDone_stale_version_is_refused_and_writes_nothing()
    {
        _view.Put(HomeFixture.Row(Pr, position: 1) with { Version = 3 });
        _ = await _h.HoldLease();
        using var human = _h.Callers.Enter(A.Caller().Human().Build());

        var answer = await Service().Handle(new MarkHomeRowDoneRequest(HomeRowId.From(Pr), Version: 2, HeadSha: null, Undo: false), Token);

        Assert.Equal("SND-HOME-003", answer.Error.Code);
        Assert.Contains("3", answer.Error.Message, StringComparison.Ordinal);   // the current version rides along
        Assert.Empty(await HomeEvents());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task MarkHomeRowDone_appends_done_with_the_next_version_and_the_pr_head()
    {
        _view.Put(HomeFixture.Row(Pr, position: 1, kind: HomeKind.ReviewRequested) with { Version = 3 });
        _ = await _h.HoldLease();
        using var human = _h.Callers.Enter(A.Caller().Human().Build());

        var answer = await Service().Handle(new MarkHomeRowDoneRequest(HomeRowId.From(Pr), Version: 3, HeadSha: "abc1234", Undo: false), Token);

        Assert.True(answer.IsSuccess, answer.IsError ? answer.Error.Message : null);
        Assert.Equal((4L, HomeState.Done, (DateTimeOffset?)_h.Clock.GetUtcNow()), (answer.Value.Row.Version, answer.Value.Row.State, answer.Value.Row.DoneAt));
        var recorded = Assert.Single(await HomeEvents());
        Assert.Equal(EventTypes.HomeRowDone, recorded.Envelope.Type);
        Assert.Equal(new HomeRowDone(HomeRowId.From(Pr), Version: 4, _h.Clock.GetUtcNow(), HeadSha: "abc1234"), _h.Events.Payload<HomeRowDone>(recorded).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task MarkHomeRowDone_undo_within_five_seconds_revives_the_row_and_after_that_is_SND_HOME_009()
    {
        _view.Put(HomeFixture.Row(Pr, position: 1) with { Version = 3 });
        _ = await _h.HoldLease();
        using var human = _h.Callers.Enter(A.Caller().Human().Build());
        var done = (await Service().Handle(new MarkHomeRowDoneRequest(HomeRowId.From(Pr), Version: 3, HeadSha: null, Undo: false), Token)).Value.Row;
        _view.Put(done);

        _h.Clock.Advance(TimeSpan.FromSeconds(4));
        var revived = await Service().Handle(new MarkHomeRowDoneRequest(HomeRowId.From(Pr), done.Version, HeadSha: null, Undo: true), Token);

        Assert.True(revived.IsSuccess, revived.IsError ? revived.Error.Message : null);
        Assert.Equal((5L, HomeState.Open, (DateTimeOffset?)null), (revived.Value.Row.Version, revived.Value.Row.State, revived.Value.Row.DoneAt));
        Assert.Equal([EventTypes.HomeRowDone, EventTypes.HomeRowRevived], [.. (await HomeEvents()).Select(static e => e.Envelope.Type)]);

        _view.Put(done);   // back to done at version 4, now 6 s later
        _h.Clock.Advance(TimeSpan.FromSeconds(6));
        var late = await Service().Handle(new MarkHomeRowDoneRequest(HomeRowId.From(Pr), done.Version, HeadSha: null, Undo: true), Token);

        Assert.Equal("SND-HOME-009", late.Error.Code);
        Assert.Equal(2, (await HomeEvents()).Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task MarkHomeRowDone_by_a_session_is_refused_and_writes_nothing()
    {
        _view.Put(HomeFixture.Row(Pr, position: 1));
        _ = await _h.HoldLease();
        using var session = _h.Callers.Enter(A.Caller().Session().Build());

        var answer = await Service().Handle(new MarkHomeRowDoneRequest(HomeRowId.From(Pr), Version: 1, HeadSha: null, Undo: false), Token);

        Assert.Equal("SND-AUTH-002", answer.Error.Code);
        Assert.Empty(await HomeEvents());
    }

    private async Task<IReadOnlyList<LedgerEvent>> HomeEvents() =>
        [.. (await _h.Store.ReadAfter(0, 1000, Token)).Value.Where(static e => e.Envelope.Type.StartsWith("home.", StringComparison.Ordinal))];
}
