using System.Globalization;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.ListHome;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.HomeRoutes;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.ListHome;

/// <summary>The Home list (home spec §8): rows in rank order by group, the first page of 60, the cursor, the snoozed read, the session's cut and the 'behind' note.</summary>
public sealed class ListHomeTests
{
    private readonly SliceHarness _slice = new();
    private readonly ViewsHarness _views = new();
    private readonly InMemoryHomeView _view = HomeFixture.View();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private readonly HomeSourceBoard _board;

    public ListHomeTests()
    {
        _board = new HomeSourceBoard(_slice.Clock);
    }

    private ListHomeService Service() => new(_view, _views.Progress, _slice.Callers, _board);

    [Fact, Trait("Lane", "unit")]
    public async Task The_page_holds_the_rows_in_rank_order_with_the_counts_of_every_bucket()
    {
        using var human = _slice.Callers.Enter(A.Caller().Human().Build());

        var page = await Service().Handle(new ListHomeRequest(), Token);

        Assert.True(page.IsSuccess, page.IsError ? page.Error.ToString() : null);
        Expect.Sequence([HomeFixture.Meta, HomeFixture.Review, HomeFixture.Ready3099, HomeFixture.Ideas, HomeFixture.Ready3101, HomeFixture.Dm], page.Value.NeedsYou.Select(r => r.Id.Value));
        Assert.Empty(page.Value.Moving);
        Assert.Equal(new HomeCounts(6, 0, 0, 0), page.Value.Counts);
        Assert.Null(page.Value.Cursor);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_first_page_is_60_rows_and_names_the_cursor_of_the_next()
    {
        for (var i = 1; i <= 70; i++)
        {
            _view.Put(HomeFixture.Row($"gh:review:a/b#{i.ToString(CultureInfo.InvariantCulture)}", position: 100 + i, i % 2 == 0 ? HomeGroup.Moving : HomeGroup.NeedsYou));
        }

        using var human = _slice.Callers.Enter(A.Caller().Human().Build());

        var first = (await Service().Handle(new ListHomeRequest(), Token)).Value;
        var second = (await Service().Handle(new ListHomeRequest(After: first.Cursor), Token)).Value;

        Assert.Equal(60, first.NeedsYou.Count + first.Moving.Count);
        Assert.NotNull(first.Cursor);
        Assert.Equal(76 - 60, second.NeedsYou.Count + second.Moving.Count);
        Assert.Null(second.Cursor);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reset_time_goes_to_the_owner_and_to_no_session(bool asSession)
    {
        var at = _slice.Clock.GetUtcNow();
        _board.NoteResets([new HomeRaise(HomeFixture.Row(HomeFixture.Dm, position: 1), Edges: []) { ResetsAt = at }]);
        using var caller = _slice.Callers.Enter(asSession ? A.Caller().Session().Build() : A.Caller().Human().Build());

        var page = (await Service().Handle(new ListHomeRequest(), Token)).Value;

        Assert.Equal(asSession ? default(DateTimeOffset?) : at, page.NeedsYou.Single(static r => r.Id.Value == HomeFixture.Dm).ResetsAt);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Split_keeps_one_group()
    {
        _view.Put(HomeFixture.Row("session:claude-code/ab12cd34", position: 9, HomeGroup.Moving, HomeKind.AgentAsking));
        using var human = _slice.Callers.Enter(A.Caller().Human().Build());

        var moving = (await Service().Handle(new ListHomeRequest(Split: HomeGroup.Moving), Token)).Value;

        Assert.Empty(moving.NeedsYou);
        Expect.Sequence(["session:claude-code/ab12cd34"], moving.Moving.Select(r => r.Id.Value));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Snoozed_reads_the_snoozed_rows_instead_of_the_open_ones()
    {
        _view.Put(HomeFixture.Row("gh:review:a/b#7", position: 7, state: HomeState.Snoozed));
        using var human = _slice.Callers.Enter(A.Caller().Human().Build());

        var snoozed = (await Service().Handle(new ListHomeRequest(Snoozed: true), Token)).Value;

        Expect.Sequence(["gh:review:a/b#7"], snoozed.NeedsYou.Select(r => r.Id.Value));
        Assert.Equal(1, snoozed.Counts.Snoozed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_gets_no_body_for_a_row_with_no_repo()
    {
        using var session = _slice.Callers.Enter(A.Caller().Session().InRepo("demo").Build());

        var page = (await Service().Handle(new ListHomeRequest(), Token)).Value;

        var dm = page.NeedsYou.Single(r => r.Id.Value == HomeFixture.Dm);
        Assert.Equal((string.Empty, 0, 0), (dm.Title, dm.Facts.Count, dm.Links.Count));
        Assert.NotEmpty(page.NeedsYou.Single(r => r.Id.Value == HomeFixture.Review).Title);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_sees_only_its_repos_rows_and_counts_only_those()
    {
        _view.Put(HomeFixture.Row("gh:review:jthorare/other#7", position: 7, repo: "other"));
        _view.Put(HomeFixture.Row("lane:recycle:qa", position: 8, kind: HomeKind.LaneRecycle, repo: null));
        using var session = _slice.Callers.Enter(A.Caller().Session().InRepo("demo").Build());

        var page = (await Service().Handle(new ListHomeRequest(), Token)).Value;

        Expect.Sequence([HomeFixture.Meta, HomeFixture.Review, HomeFixture.Ready3099, HomeFixture.Ideas, HomeFixture.Ready3101, HomeFixture.Dm], page.NeedsYou.Select(r => r.Id.Value));
        Assert.Equal(6, page.Counts.NeedsYou);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_with_no_repo_sees_only_the_rows_of_no_repo_and_no_body()
    {
        using var session = _slice.Callers.Enter(A.Caller().Session().Build());

        var page = (await Service().Handle(new ListHomeRequest(), Token)).Value;

        var dm = Assert.Single(page.NeedsYou);
        Assert.Equal(HomeFixture.Dm, dm.Id.Value);
        Assert.Equal(string.Empty, dm.Title);
        Assert.Equal(1, page.Counts.NeedsYou);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_owner_sees_every_repos_rows()
    {
        _view.Put(HomeFixture.Row("gh:review:jthorare/other#7", position: 7, repo: "other"));
        using var human = _slice.Callers.Enter(A.Caller().Human().Build());

        var page = (await Service().Handle(new ListHomeRequest(), Token)).Value;

        Assert.Contains("gh:review:jthorare/other#7", page.NeedsYou.Select(r => r.Id.Value), StringComparer.Ordinal);
        Assert.Equal(7, page.Counts.NeedsYou);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Degraded_says_behind_when_the_views_trail_the_ledger()
    {
        _views.Progress.Publish(new ViewsStatus(5, 9, _slice.Clock.GetUtcNow(), Rebuilding: false, Stalled: false, StalledAt: null, StalledType: null));
        using var human = _slice.Callers.Enter(A.Caller().Human().Build());

        var page = (await Service().Handle(new ListHomeRequest(), Token)).Value;

        var behind = Assert.Single(page.Degraded);
        Assert.Equal(("behind", "4 events"), (behind.Code, behind.Detail));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_call_without_a_caller_is_refused()
    {
        var page = await Service().Handle(new ListHomeRequest(), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, page.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_page_names_each_source_and_says_which_could_not_be_read()
    {
        _board.Record(new HomeSourceRead("home-runs", Ok: true));
        _board.Record(new HomeSourceRead("aw-meta-owner", Ok: false, "aw-meta exited 2"));
        using var human = _slice.Callers.Enter(A.Caller().Human().Build());

        var page = (await Service().Handle(new ListHomeRequest(), Token)).Value;

        Assert.Equal(["aw-meta-owner", "home-runs"], [.. page.Sources.Select(static s => s.Name)]);
        Assert.Equal([HomeSourceState.Unavailable, HomeSourceState.Ok], [.. page.Sources.Select(static s => s.State)]);
        Assert.Equal("aw-meta exited 2", page.Sources[0].Reason);
        var degraded = Assert.Single(page.Degraded);
        Assert.Equal(("source-unavailable", "aw-meta-owner: aw-meta exited 2"), (degraded.Code, degraded.Detail));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_source_that_is_not_set_up_is_listed_as_such_and_degrades_nothing()
    {
        _board.Record(new HomeSourceRead("aw-meta-owner", Ok: false, "no aw-meta") { NotSetUp = true });
        using var human = _slice.Callers.Enter(A.Caller().Human().Build());

        var page = (await Service().Handle(new ListHomeRequest(), Token)).Value;

        Assert.Equal(new HomeSourceHealth("aw-meta-owner", HomeSourceState.NotSetUp, LastGoodRead: null, "no aw-meta"), Assert.Single(page.Sources));
        Assert.Empty(page.Degraded);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Every_row_is_served_with_the_urgency_the_filter_reads()
    {
        _view.Put(HomeFixture.Row("gh:review:a/b#7", position: 7, HomeGroup.Moving) with { Rank = new HomeRank(0, 5, 0, 7) });
        using var human = _slice.Callers.Enter(A.Caller().Human().Build());

        var all = (await Service().Handle(new ListHomeRequest(), Token)).Value;

        Assert.Equal(HomeUrgency.Waiting, Assert.Single(all.Moving).Urgency);
        Assert.Equal(HomeUrgency.Blocking, all.NeedsYou.Single(static r => r.Id.Value == HomeFixture.Meta).Urgency);
        foreach (var urgency in Enum.GetValues<HomeUrgency>())
        {
            var filtered = (await Service().Handle(new ListHomeRequest(Filter: new HomeFilter(Urgency: urgency)), Token)).Value;
            Assert.Equal(all.NeedsYou.Concat(all.Moving).Where(r => r.Urgency == urgency).Select(static r => r.Id.Value), filtered.NeedsYou.Concat(filtered.Moving).Select(static r => r.Id.Value), StringComparer.Ordinal);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_gets_a_sources_state_without_its_reason()
    {
        _board.Record(new HomeSourceRead("aw-meta-owner", Ok: false, "/home/sam/.agentic-workflow/meta/meta.db does not exist"));
        using var session = _slice.Callers.Enter(A.Caller().Session().InRepo("demo").Build());

        var page = (await Service().Handle(new ListHomeRequest(), Token)).Value;

        Assert.Equal(HomeSourceState.Unavailable, page.Sources[0].State);
        Assert.Null(page.Sources[0].Reason);
        Assert.Equal("aw-meta-owner", Assert.Single(page.Degraded).Detail);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_filter_narrows_the_page_to_a_repo_and_a_session_still_sees_only_its_own()
    {
        _view.Put(HomeFixture.Row("gh:review:jthorare/other#7", position: 7, repo: "other"));
        using (_slice.Callers.Enter(A.Caller().Human().Build()))
        {
            var page = (await Service().Handle(new ListHomeRequest(Filter: new HomeFilter(Repo: RepoName.From("other"))), Token)).Value;

            Assert.Equal("gh:review:jthorare/other#7", Assert.Single(page.NeedsYou).Id.Value);
            Assert.Equal(7, page.Counts.NeedsYou);
        }

        using var session = _slice.Callers.Enter(A.Caller().Session().InRepo("demo").Build());
        var cut = (await Service().Handle(new ListHomeRequest(Filter: new HomeFilter(Repo: RepoName.From("other"))), Token)).Value;

        Assert.Empty(cut.NeedsYou);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_read_gets_the_owner_queue_unless_it_asks_for_the_minion_queue()
    {
        _view.Put(HomeFixture.Row("lane:recycle:api", position: 200, HomeGroup.NeedsYou) with { Channel = HomeChannel.Minion });
        using var human = _slice.Callers.Enter(A.Caller().Human().Build());

        var owner = (await Service().Handle(new ListHomeRequest(), Token)).Value;
        var minion = (await Service().Handle(new ListHomeRequest(Channel: HomeChannel.Minion), Token)).Value;

        Assert.DoesNotContain(owner.NeedsYou, static r => r.Id.Value == "lane:recycle:api");
        Expect.Sequence(["lane:recycle:api"], minion.NeedsYou.Select(static r => r.Id.Value));
        Assert.Equal(HomeChannel.Minion, Assert.Single(minion.NeedsYou).Channel);
        Assert.Equal((6, 1), (owner.Counts.NeedsYou, owner.Counts.Minion));
    }
}
