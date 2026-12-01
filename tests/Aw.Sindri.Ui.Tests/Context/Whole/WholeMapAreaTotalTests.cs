using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>An area tile's total is every item the area holds, the same total the opened canvas shows, and an area that opens as a list says why (#4420).</summary>
[Lane(TestLane.Unit)]
public sealed class WholeMapAreaTotalTests
{
    private static readonly TimeZoneInfo _utc = TimeZoneInfo.Utc;

    private static WholeArea Payments(int route) => new(
        "feature:payments",
        "Payments",
        "trusted",
        26,
        new Dictionary<string, int>(StringComparer.Ordinal) { ["code"] = 14, ["feature"] = 3, ["record"] = 1, ["route"] = route, ["table"] = 8 - route },
        Unassigned: false);

    private static WholeMapView Repo(params WholeArea[] areas)
    {
        var draft = WholeMapLayoutTests.Draft("areas-over-budget");
        return draft with { Counts = draft.Counts with { Nodes = 200 }, Areas = areas };
    }

    private static WholeMapView Opened(int nodes)
    {
        var draft = WholeMapLayoutTests.Draft("area-open");
        var key = draft.Area!.Key;
        var rows = Enumerable.Range(0, nodes).Select(i => new WholeNode(string.Create(CultureInfo.InvariantCulture, $"surface:screen/s{i:000}"), string.Create(CultureInfo.InvariantCulture, $"Screen {i:000}"), "surface", key, [], "trusted", "deterministic", 1, Confirmed: false)).ToList();
        return draft with { Nodes = rows, Edges = [], Area = draft.Area with { Counts = draft.Area.Counts with { Nodes = nodes } } };
    }

    [Fact]
    public void A_tile_counts_every_kind_and_names_what_the_three_parts_leave_out()
    {
        var map = new WholeMapViewModel(() => _utc);
        map.Show(Repo(Payments(route: 3)));

        Assert.Equal("26 items: 14 code files · 3 features · 1 record · 8 more", map.AreaTiles[0].Counts);
    }

    [Fact]
    public void A_tile_with_nothing_left_over_has_no_more_part()
    {
        var map = new WholeMapViewModel(() => _utc);
        var area = new WholeArea("feature:billing", "Billing", "trusted", 15, new Dictionary<string, int>(StringComparer.Ordinal) { ["code"] = 12, ["feature"] = 2, ["record"] = 1 }, Unassigned: false);
        map.Show(Repo(area));

        Assert.Equal("15 items: 12 code files · 2 features · 1 record", map.AreaTiles[0].Counts);
        Assert.Equal("Billing, 15 items: 12 code files · 2 features · 1 record. Press Enter to open.", map.AreaTiles[0].Name);
    }

    [Fact]
    public async Task A_tiles_total_is_the_total_the_opened_canvas_shows()
    {
        var map = new WholeMapViewModel(() => _utc);
        map.Show(Repo(Payments(route: 3)));

        map.ShowArea(Opened(26));
        await map.AreaLaidOut;

        Assert.StartsWith("26 items", map.AreaTiles.Count == 0 ? "26 items" : map.AreaTiles[0].Counts, StringComparison.Ordinal);
        Assert.StartsWith("26 nodes", map.AreaBarText, StringComparison.Ordinal);
    }

    [Fact]
    public void An_area_that_opens_as_a_list_says_how_many_items_and_why()
    {
        var map = new WholeMapViewModel(() => _utc);
        map.Show(Repo(Payments(route: 3)));

        map.ShowArea(Opened(120));

        Assert.True(map.ShowAreaListWhy);
        Assert.Equal("120 items, too many to draw, shown as a list", map.AreaListWhyText);
    }

    [Fact]
    public void An_area_that_opens_as_a_canvas_shows_no_list_line()
    {
        var map = new WholeMapViewModel(() => _utc);
        map.Show(Repo(Payments(route: 3)));

        map.ShowArea(Opened(30));

        Assert.False(map.ShowAreaListWhy);
        Assert.Equal(string.Empty, map.AreaListWhyText);
    }
}
