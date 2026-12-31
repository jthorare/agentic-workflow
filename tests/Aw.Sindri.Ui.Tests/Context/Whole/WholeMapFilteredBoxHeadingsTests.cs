using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// Issues 4610 and 4633, the class: a camera box is bounded by the cards it was asked to show. However a filter is set (a search, a zoom on an answer, a
/// drill into a band), every box the whole map hands the canvas (the fit box and each zoom request) has the top, the bottom and the height of
/// <see cref="WholeZoomBox.Around"/> on those cards, whatever the distance to the column headings; its sides stay inside the columns that hold a card (the
/// canvas keeps a heading in view by where it draws it). The inputs are every node of 4 layout drafts and a tall map: one column of 800 code cards and
/// one feature card in a second column, linked from the lowest code card.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class WholeMapFilteredBoxHeadingsTests
{
    private const string Tall = "tall";
    private const string TallArea = "feature:tall";
    private const string NeighbourArea = "area:unassigned";
    private const double Eps = 1e-9;

    private static readonly TimeZoneInfo _utc = TimeZoneInfo.Utc;

    private static WholeMapView Draft(string draft)
    {
        if (draft != Tall)
        {
            return WholeMapLayoutTests.Draft(draft);
        }

        var areas = new List<WholeArea>
        {
            new(TallArea, "Tall", "trusted", 800, new Dictionary<string, int>(StringComparer.Ordinal), Unassigned: false),
            new(NeighbourArea, "Neighbour", "trusted", 1, new Dictionary<string, int>(StringComparer.Ordinal), Unassigned: true),
        };
        var nodes = Enumerable.Range(0, 800)
            .Select(i => new WholeNode("code:f" + i.ToString("000", CultureInfo.InvariantCulture), "Code " + i.ToString(CultureInfo.InvariantCulture), "code", TallArea, [], "trusted", "human", 1, Confirmed: true))
            .Append(new WholeNode("feature:next", "Next", "feature", NeighbourArea, [], "trusted", "human", 1, Confirmed: true))
            .ToList();
        var edges = new List<WholeEdge> { new("code:f799", "feature:next", "part-of", "edge:low", "human", 1, Confirmed: true) };
        return WholeMapLayoutTests.Draft("nodes-small") with { Areas = areas, AreaEdges = [], Nodes = nodes, Edges = edges };
    }

    // The map on a draft, with every box it asks the camera for collected. An open area draws tiles and no column, so its drafts hold no heading: the box only has to exist.
    private static (WholeMapViewModel Map, List<WholeRect> Asked) Show(string draft)
    {
        var map = new WholeMapViewModel(() => _utc);
        var asked = new List<WholeRect>();
        map.ZoomRequested += (_, e) => asked.Add(e.Value);
        map.Show(Draft(draft));
        return (map, asked);
    }

    // Every key of a draft; the tall map's 801 cards are too many to walk, so a few: the first, the middle, the lowest and the neighbour's.
    private static List<string> Keys(string draft, WholeMapViewModel map) =>
        draft == Tall ? ["code:f000", "code:f400", "code:f799", "feature:next"] : [.. map.Geometry!.Nodes.Select(n => n.Key)];

    /// <summary>What a box gets wrong against the rule: the cards' own top, bottom and height, and sides inside the columns holding a card.</summary>
    /// <param name="shown">What is drawn.</param>
    /// <param name="box">The box the camera gets.</param>
    /// <param name="targets">The cards the camera was asked to show.</param>
    /// <returns>Empty when the box keeps the rule; else what is off, with the numbers.</returns>
    internal static string Breaks(WholeMapGeometry shown, WholeRect box, IReadOnlyList<WholeRect> targets)
    {
        var cards = WholeZoomBox.Around(targets);
        var holding = shown.Columns.Where(c => targets.Any(r => r.CenterX >= c.Rect.X && r.CenterX <= c.Rect.Right)).ToList();
        var wrong = new List<string>();
        if (Math.Abs(box.Y - cards.Y) > Eps || Math.Abs(box.Bottom - cards.Bottom) > Eps || Math.Abs(box.Height - cards.Height) > Eps)
        {
            wrong.Add(string.Create(CultureInfo.InvariantCulture, $"its top {box.Y}, bottom {box.Bottom} and height {box.Height} are not the cards' {cards.Y}, {cards.Bottom} and {cards.Height}"));
        }

        if (holding.Count > 0)
        {
            var (left, right) = (holding.Min(c => c.Rect.X), holding.Max(c => c.Rect.Right));
            if (box.X < left - Eps || box.Right > right + Eps)
            {
                wrong.Add(string.Create(CultureInfo.InvariantCulture, $"its sides {box.X}..{box.Right} run past the columns that hold a card, {left}..{right}"));
            }
        }

        return string.Join("; ", wrong);
    }

    private static void KeepsTheRule(WholeMapViewModel map, WholeRect box, IReadOnlyList<WholeRect> targets, string how)
    {
        var broken = Breaks(map.Shown!, box, targets);
        Assert.True(broken.Length == 0, $"{how}: the box {box} breaks the rule: {broken}");
    }

    private static List<WholeRect> Shown(WholeMapViewModel map) =>
        [.. map.Shown!.Nodes.Select(n => n.Rect).Concat(map.Shown.Tiles.Select(t => t.Rect))];

    [Theory]
    [InlineData("nodes-small")]
    [InlineData("area-open")]
    [InlineData("concept-open")]
    [InlineData("concept-area-open")]
    [InlineData(Tall)]
    public void A_search_on_any_item_builds_each_box_from_its_cards(string draft)
    {
        var keys = Keys(draft, Show(draft).Map);
        Assert.NotEmpty(keys);

        foreach (var key in keys)
        {
            var (map, asked) = Show(draft);
            var hit = map.Geometry!.Nodes.Single(n => n.Key == key).Rect;

            map.ApplySearch([new MapSearchHit(key, "feature", key, Area: null)], hitAreas: [], zoomed: false);

            Assert.True(map.FitBox.HasValue);
            KeepsTheRule(map, map.FitBox!.Value, Shown(map), $"{draft}, the fit after a search on {key}");
            KeepsTheRule(map, Assert.Single(asked), [hit], $"{draft}, a search on {key}");
        }
    }

    [Theory]
    [InlineData("nodes-small")]
    [InlineData("area-open")]
    [InlineData("concept-open")]
    [InlineData("concept-area-open")]
    [InlineData(Tall)]
    public void A_zoom_on_any_item_builds_each_box_from_its_cards(string draft)
    {
        var keys = Keys(draft, Show(draft).Map);
        Assert.NotEmpty(keys);

        foreach (var key in keys)
        {
            var (map, asked) = Show(draft);
            var hit = map.Geometry!.Nodes.Single(n => n.Key == key).Rect;

            Assert.True(map.Zoom([key]));

            Assert.True(map.FitBox.HasValue);
            KeepsTheRule(map, map.FitBox!.Value, Shown(map), $"{draft}, the fit after a zoom on {key}");
            KeepsTheRule(map, Assert.Single(asked), [hit], $"{draft}, a zoom on {key}");
        }
    }

    [Theory]
    [InlineData("nodes-small")]
    [InlineData("concept-open")]
    public void A_drill_into_any_band_builds_the_fit_box_from_the_drawn_cards(string draft)
    {
        var map = new WholeMapViewModel(() => _utc);
        map.EnterConcept("Tab groups");
        map.Show(WholeMapLayoutTests.Draft(draft));
        var bands = map.Geometry!.Bands.Select(b => b.Band).Distinct().ToList();
        Assert.NotEmpty(bands);

        foreach (var band in bands)
        {
            map.DrillInto(band);

            Assert.True(map.IsDrilled);
            Assert.True(map.FitBox.HasValue);
            var cards = Shown(map);
            if (cards.Count == 0)
            {
                Assert.Equal(map.Geometry.World, map.FitBox);   // a band with no card drawn has no cards' box: the fit falls back to the world
            }
            else
            {
                KeepsTheRule(map, map.FitBox!.Value, cards, $"{draft}, a drill into {band}");
            }

            Assert.True(map.ExitDrill());
        }
    }

    [Fact]
    public void With_no_filter_the_fit_is_the_whole_world()
    {
        var (map, _) = Show("nodes-small");

        Assert.Equal(map.Geometry!.World, map.FitBox);
        Assert.NotEmpty(map.Shown!.Columns);
    }
}
