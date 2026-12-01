using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Concepts;

namespace Aw.Sindri.Ui.Tests.Context.Concepts;

/// <summary>A concept row's bar is its share of the biggest concept's files on a square-root scale, 120 px at most, 2 px at least (#2976).</summary>
[Lane(TestLane.Unit)]
public sealed class ConceptBarShareTests
{
    private static ConceptLayerViewModel Layer(IReadOnlyList<ContextConcept> concepts, ConceptOther? other = null)
    {
        var layer = new ConceptLayerViewModel(_ => { });
        layer.Show(AConcepts.Ok(concepts, other));
        return layer;
    }

    private static ContextConcept Concept(string key, int files) => AConcepts.Concept("concept:" + key, key, features: 0, code: files);

    private static double[] Bars(ConceptLayerViewModel layer) => [.. layer.Rows.OfType<ConceptTileViewModel>().Select(t => Math.Round(t.BarWidth))];

    [Fact]
    public void The_bar_follows_the_square_root_of_the_share_of_the_biggest_concept()
    {
        var layer = Layer([Concept("scheduling", 4000), Concept("billing", 900), Concept("export", 120), Concept("tail", 3)]);

        var bars = layer.Tiles.ToDictionary(t => t.Name, t => Math.Round(t.BarWidth), StringComparer.Ordinal);

        Assert.Equal((120d, 57d, 21d, 3d), (bars["scheduling"], bars["billing"], bars["export"], bars["tail"]));
    }

    [Fact]
    public void A_concept_with_a_file_gets_at_least_two_pixels()
    {
        var layer = Layer([Concept("big", 1_000_000), Concept("one", 1)]);

        var one = layer.Tiles.Single(t => string.Equals(t.Name, "one", StringComparison.Ordinal));

        Assert.Equal(2d, one.BarWidth);
    }

    [Fact]
    public void A_concept_with_no_files_has_no_bar()
    {
        var layer = Layer([Concept("big", 40), Concept("empty", 0)]);

        var empty = layer.Tiles.Single(t => string.Equals(t.Name, "empty", StringComparison.Ordinal));

        Assert.Equal(0d, empty.BarWidth);
    }

    [Fact]
    public void The_Other_row_has_no_bar_and_does_not_set_the_scale()
    {
        var layer = Layer([Concept("billing", 100)], AConcepts.Other(code: 9000));

        var other = layer.Tiles.Single(t => string.Equals(t.Id, "concept:other", StringComparison.Ordinal));
        var billing = layer.Tiles.Single(t => string.Equals(t.Name, "billing", StringComparison.Ordinal));

        Assert.Equal((0d, 120d), (other.BarWidth, billing.BarWidth));
    }

    [Fact]
    public void The_bar_scale_follows_the_rows_in_the_list()
    {
        var layer = Layer([Concept("a", 400), Concept("b", 100)]);

        Assert.Equal([120d, 60d], Bars(layer));
    }
}
