using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// The class check of issue 4306: every count text the whole map shows beside the canvas (the count line, each lane heading, the canvas's accessible name)
/// equals a recount of what <see cref="WholeMapViewModel.Shown"/> holds, for each way the filter gets set (a search, a zoom on an answer), and goes back to
/// the whole map's totals when the filter ends. Expected values come from Shown, not from pinned strings; one fact pins the filtered wording.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class WholeMapFilteredCountsTests
{
    private const string Match = "feature:tabs.tab-groups";

    private static readonly TimeZoneInfo _utc = TimeZoneInfo.Utc;
    private static readonly DateTimeOffset _built = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static TheoryData<string> Filters => ["search", "zoom"];

    // The whole map's line: the links number counts only links with a line at rest (#4618).
    private static string Whole(WholeMapViewModel map) => string.Create(CultureInfo.InvariantCulture, $"14 items · {WholeMapDrawnLinksTests.RestingLinks(map.Geometry!)} links · built 1 Jan 2026 00:00");

    private static WholeMapViewModel Show()
    {
        var map = new WholeMapViewModel(() => _utc);
        map.Show(WholeMapLayoutTests.Draft("nodes-small"));
        return map;
    }

    // Sets the filter one of the ways the map has.
    private static void Filter(WholeMapViewModel map, string how)
    {
        if (string.Equals(how, "search", StringComparison.Ordinal))
        {
            map.ApplySearch([new MapSearchHit(Match, "feature", Match, Area: null)], hitAreas: [], zoomed: false);
        }
        else
        {
            Assert.True(map.Zoom([Match]));
        }
    }

    // Lifts the filter the way it was set.
    private static void Lift(WholeMapViewModel map, string how)
    {
        if (string.Equals(how, "search", StringComparison.Ordinal))
        {
            map.EndSearch();
        }
        else
        {
            map.Unzoom();
        }
    }

    // A band's heading recounted from the nodes drawn, without the code under test's own recount.
    private static string Recount(WholeMapGeometry shown, WholeBand band) =>
        NodeBands.Meta(shown.Nodes.Where(n => NodeBands.Of(n.Kind) == band).GroupBy(n => n.Kind, StringComparer.Ordinal).Select(g => new KeyValuePair<string, int>(g.Key, g.Count())));

    private static List<string> Raised(WholeMapViewModel map)
    {
        var raised = new List<string>();
        map.PropertyChanged += (_, e) => raised.Add(e.PropertyName ?? string.Empty);
        return raised;
    }

    [Theory]
    [MemberData(nameof(Filters))]
    public void The_count_line_counts_what_the_filter_draws_against_the_whole_map(string how)
    {
        var map = Show();
        var counts = map.Answer!.Counts;

        Filter(map, how);

        var shown = map.Shown!;
        Assert.True(shown.Nodes.Count > 0 && shown.Nodes.Count < map.Geometry!.Nodes.Count);
        Assert.Equal(Labels.ContextWholeSizeFiltered((shown.Nodes.Count, counts.Nodes), (WholeMapDrawnLinksTests.RestingLinks(shown), counts.Edges), _built), map.SizeText);
    }

    [Theory]
    [MemberData(nameof(Filters))]
    public void Each_lane_heading_counts_the_nodes_the_filter_draws_in_it(string how)
    {
        var map = Show();
        var before = map.Geometry!.Bands.ToDictionary(b => b.Band, b => b.Meta);

        Filter(map, how);

        var shown = map.Shown!;
        Assert.NotEmpty(shown.Bands);
        Assert.All(shown.Bands, band => Assert.Equal(Recount(shown, band.Band), band.Meta));
        Assert.Contains(shown.Bands, band => !string.Equals(before[band.Band], band.Meta, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Filters))]
    public void The_canvas_name_reads_the_bands_the_filter_draws_with_their_recount(string how)
    {
        var map = Show();
        var unfiltered = map.CanvasName;

        Filter(map, how);

        var shown = map.Shown!;
        var expected = Labels.ContextWholeCanvasBands(shown.Bands.OrderBy(b => b.Top).Select(b => (NodeBands.Title(b.Band), Recount(shown, b.Band))));
        Assert.Equal(expected, map.CanvasName);
        Assert.NotEqual(unfiltered, map.CanvasName, StringComparer.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Filters))]
    public void Every_count_text_goes_back_to_the_whole_map_when_the_filter_ends(string how)
    {
        var map = Show();
        var (line, name, bands) = (map.SizeText, map.CanvasName, map.Shown!.Bands.Select(b => b.Meta).ToList());
        Filter(map, how);

        Lift(map, how);

        Assert.Equal(Whole(map), line);
        Assert.Equal((line, name), (map.SizeText, map.CanvasName));
        Assert.Equal(bands, map.Shown!.Bands.Select(b => b.Meta), StringComparer.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Filters))]
    public void Setting_and_lifting_the_filter_tell_the_view_the_count_line_and_the_canvas_name_changed(string how)
    {
        var map = Show();
        var raised = Raised(map);

        Filter(map, how);
        var set = raised.ToList();
        raised.Clear();
        Lift(map, how);

        Assert.Contains(nameof(WholeMapViewModel.SizeText), set, StringComparer.Ordinal);
        Assert.Contains(nameof(WholeMapViewModel.CanvasName), set, StringComparer.Ordinal);
        Assert.Contains(nameof(WholeMapViewModel.SizeText), raised, StringComparer.Ordinal);
        Assert.Contains(nameof(WholeMapViewModel.CanvasName), raised, StringComparer.Ordinal);
    }

    [Fact]
    public void A_search_that_draws_six_of_fourteen_items_says_so_in_these_words()
    {
        var map = Show();

        Filter(map, "search");

        Assert.Equal("6 of 14 items · 4 of 15 links · built 1 Jan 2026 00:00", map.SizeText);
    }

    [Fact]
    public void A_search_with_no_match_counts_nothing_of_the_whole_map()
    {
        var map = Show();

        map.ApplySearch([new MapSearchHit("feature:not.on.the.map", "feature", "x", Area: null)], hitAreas: [], zoomed: false);

        Assert.Empty(map.Shown!.Nodes);
        Assert.Equal(Labels.ContextWholeSizeFiltered((0, 14), (0, 15), _built), map.SizeText);
        Assert.Equal(Labels.ContextWholeCanvasName, map.CanvasName);
    }

    // The issue's other two guesses (#4306): a card under another card, or a map that holds 13. With no search the map draws every item it counts.
    [Fact]
    public void With_no_search_every_counted_item_is_drawn_once_and_Pane_layout_is_among_them()
    {
        var map = Show();

        Assert.Equal(Whole(map), map.SizeText);
        Assert.Equal(14, map.Shown!.Nodes.Count);
        Assert.Contains(map.Shown!.Nodes, n => string.Equals(n.Key, "thing:pane-layout", StringComparison.Ordinal));
        Assert.Equal(14, map.Shown!.Nodes.Select(n => n.Rect).Distinct().Count());   // no card sits on another

        Filter(map, "search");
        Assert.DoesNotContain(map.Shown!.Nodes, n => string.Equals(n.Key, "thing:pane-layout", StringComparison.Ordinal));
        Lift(map, "search");

        Assert.Contains(map.Shown!.Nodes, n => string.Equals(n.Key, "thing:pane-layout", StringComparison.Ordinal));
        Assert.Equal(Whole(map), map.SizeText);
    }
}
