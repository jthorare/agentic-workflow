using System.Diagnostics;
using System.Globalization;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.HomeRoutes;

namespace Aw.Sindri.Tests.Home;

/// <summary>The one paging rule every Home reader shares (home spec §8).</summary>
public sealed class HomePagingTests
{
    private static readonly HomeState[] _open = [HomeState.Open];

    [Fact, Trait("Lane", "unit")]
    public void Rows_come_in_position_order_then_id_order()
    {
        HomeRow[] rows = [HomeRowSamples.Row("gh:pr:b#2", position: 1), HomeRowSamples.Row("gh:pr:a#1", position: 1), HomeRowSamples.Row("gh:pr:c#3", position: 0)];

        var page = HomePaging.Page(rows, new HomeQuery(Group: null, _open, After: null, Limit: 0));

        Expect.Sequence(["gh:pr:c#3", "gh:pr:a#1", "gh:pr:b#2"], page.Rows.Select(static r => r.Id.Value));
        Assert.Null(page.Cursor);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_cursor_names_the_last_row_and_the_next_page_starts_after_it()
    {
        HomeRow[] rows = [.. Enumerable.Range(0, 5).Select(static i => HomeRowSamples.Row($"gh:pr:r#{i.ToString(CultureInfo.InvariantCulture)}", position: i))];

        var first = HomePaging.Page(rows, new HomeQuery(Group: null, _open, After: null, Limit: 2));
        var second = HomePaging.Page(rows, new HomeQuery(Group: null, _open, first.Cursor, Limit: 2));
        var last = HomePaging.Page(rows, new HomeQuery(Group: null, _open, second.Cursor, Limit: 2));

        Assert.Equal(("gh:pr:r#1", "gh:pr:r#3", null), (first.Cursor, second.Cursor, last.Cursor));
        Expect.Sequence(["gh:pr:r#4"], last.Rows.Select(static r => r.Id.Value));
    }

    [Fact, Trait("Lane", "unit")]
    public void Counts_cover_the_whole_view_and_not_the_filter()
    {
        HomeRow[] rows =
        [
            HomeRowSamples.Row("gh:pr:a#1"),
            HomeRowSamples.Row("gh:pr:b#2", group: HomeGroup.Moving),
            HomeRowSamples.Row("gh:pr:c#3", state: HomeState.Snoozed),
            HomeRowSamples.Row("gh:pr:d#4", state: HomeState.Done),
        ];

        var page = HomePaging.Page(rows, new HomeQuery(HomeGroup.Moving, _open, After: null, Limit: 10));

        Expect.Sequence(["gh:pr:b#2"], page.Rows.Select(static r => r.Id.Value));
        Assert.Equal(new HomeCounts(NeedsYou: 1, Moving: 1, Snoozed: 1, Done: 1), page.Counts);
    }

    [Fact, Trait("Lane", "unit")]
    public void List_orders_the_example_rows_by_blocks_not_by_id()
    {
        var page = HomePaging.Page(HomeFixture.UnrankedRows(), HomeFixture.Edges(), new HomeQuery(Group: null, _open, After: null, Limit: 0));

        Expect.Sequence([HomeFixture.Meta, HomeFixture.Review, HomeFixture.Ready3099, HomeFixture.Ideas, HomeFixture.Ready3101, HomeFixture.Dm], page.Rows.Select(static r => r.Id.Value));
        Assert.Equal([3, 2, 2, 2, 1, 0], page.Rows.Select(static r => r.Rank.Blocks));
        Assert.Equal([1, 2, 3, 4, 5, 6], page.Rows.Select(static r => r.Rank.Position));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_later_page_keeps_the_rank_of_the_whole_list()
    {
        var query = new HomeQuery(Group: null, _open, After: null, Limit: 0);

        var all = HomePaging.Page(HomeFixture.UnrankedRows(), HomeFixture.Edges(), query);
        var tail = HomePaging.Page(HomeFixture.UnrankedRows(), HomeFixture.Edges(), query with { After = HomeFixture.Review });

        Assert.Equal(3, all.Rows[0].Rank.Blocks);
        Assert.Equal(all.Rows.Skip(2).Select(static r => r.Rank), tail.Rows.Select(static r => r.Rank));
    }

    [Fact, Trait("Lane", "unit")]
    public void Ranking_five_thousand_rows_and_twenty_thousand_edges_stays_under_50_ms()
    {
        var rows = Enumerable.Range(0, 5000).Select(static i => HomeRowSamples.Row(Id(i), position: 0)).ToList();
        var edges = Enumerable.Range(0, 5000)
            .SelectMany(static i => Enumerable.Range(1, 4).Select(k => new HomeEdge(Id(i), Id((i * 7) + k), HomeEdgeKind.Closes)))
            .ToList();
        var query = new HomeQuery(Group: null, _open, After: null, Limit: 0);
        _ = HomePaging.Page(rows, edges, query);

        var watch = Stopwatch.StartNew();
        var page = HomePaging.Page(rows, edges, query);
        watch.Stop();

        Assert.True(watch.ElapsedMilliseconds < 50, $"ranking took {watch.ElapsedMilliseconds} ms");
        Assert.True(page.Rows[0].Rank.Blocks > 0);
    }

    private static string Id(int i) => "x:r" + (i % 5000).ToString(CultureInfo.InvariantCulture);
}
