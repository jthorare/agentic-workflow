using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// Issue 4788: the view fits the camera from scratch only when <see cref="WholeMapViewModel.FitGeneration"/> moves. A search zoom, a zoom on an answer and a
/// bulk Changed() (Head) must leave it alone, or a refit lands over a zoom move that has not drawn a frame yet. A new answer moves it by exactly one.
/// The map has one column of 800 code cards and a neighbour feature linked from the lowest card.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class WholeMapFitGenerationTests
{
    private const string Hit = "code:f799";
    private const string TallArea = "feature:tall";
    private const string NeighbourArea = "area:unassigned";

    private static readonly TimeZoneInfo _utc = TimeZoneInfo.Utc;

    private static WholeMapView Draft()
    {
        var areas = new List<WholeArea>
        {
            new(TallArea, "Tall", "trusted", 800, new Dictionary<string, int>(StringComparer.Ordinal), Unassigned: false),
            new(NeighbourArea, "Neighbour", "trusted", 1, new Dictionary<string, int>(StringComparer.Ordinal), Unassigned: true),
        };
        var nodes = Enumerable.Range(0, 800)
            .Select(i => new WholeNode("code:f" + i.ToString("000", CultureInfo.InvariantCulture), "Code " + i.ToString(CultureInfo.InvariantCulture), "code", TallArea, [], "trusted", "human", 1, Confirmed: true))
            .Append(new WholeNode("feature:next", "Next", "feature", NeighbourArea, [], "trusted", "human", 1, Confirmed: true))
            .ToList();
        var edges = new List<WholeEdge> { new(Hit, "feature:next", "part-of", "edge:low", "human", 1, Confirmed: true) };
        return WholeMapLayoutTests.Draft("nodes-small") with { Areas = areas, AreaEdges = [], Nodes = nodes, Edges = edges };
    }

    private static WholeMapViewModel Shown(out List<string> raised)
    {
        var map = new WholeMapViewModel(() => _utc);
        map.Show(Draft());
        var names = new List<string>();
        map.PropertyChanged += (_, e) => names.Add(e.PropertyName ?? string.Empty);
        raised = names;
        return map;
    }

    [Fact]
    public void A_search_zoom_does_not_ask_for_a_fit_from_scratch()
    {
        var map = Shown(out var raised);
        var before = map.FitGeneration;

        var zoomed = map.Zoom([Hit]);
        map.ApplySearch([new MapSearchHit(Hit, "code", Hit, Area: null)], hitAreas: [], zoomed: zoomed);

        Assert.True(zoomed);
        Assert.Equal(before, map.FitGeneration);
        Assert.DoesNotContain(nameof(WholeMapViewModel.FitGeneration), raised, StringComparer.Ordinal);
    }

    [Fact]
    public void A_search_with_no_zoom_does_not_ask_for_a_fit_from_scratch()
    {
        var map = Shown(out _);
        var before = map.FitGeneration;

        map.ApplySearch([new MapSearchHit(Hit, "code", Hit, Area: null)], hitAreas: [], zoomed: false);

        Assert.Equal(before, map.FitGeneration);
    }

    [Fact]
    public void A_new_answer_asks_for_one_fit_from_scratch()
    {
        var map = Shown(out var raised);
        var before = map.FitGeneration;

        map.Show(Draft());

        Assert.Equal(before + 1, map.FitGeneration);
        Assert.Equal(1, raised.Count(name => string.Equals(name, nameof(WholeMapViewModel.FitGeneration), StringComparison.Ordinal)));
    }

    [Fact]
    public void A_bulk_change_does_not_ask_for_a_fit_from_scratch()
    {
        var map = Shown(out var raised);
        var before = map.FitGeneration;

        map.ListReading();

        Assert.Contains(nameof(WholeMapViewModel.Head), raised, StringComparer.Ordinal);
        Assert.Equal(before, map.FitGeneration);
        Assert.DoesNotContain(nameof(WholeMapViewModel.FitGeneration), raised, StringComparer.Ordinal);
    }
}
