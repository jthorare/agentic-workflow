using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>UX pass A-15: the labels on the map's edges never lie on one another; a label that finds no free place is left out.</summary>
[Lane(TestLane.Unit)]
public sealed class WholePillPlacerTests
{
    private static WholePill Pill(string words, double x, double y, double scale = 1.0)
    {
        var (width, height) = WholePillPlacer.SizeOf(words, scale);
        return new(new WholeEdgeStyle(Dashed: false, words), x, y, width, height);
    }

    private static WholePill Measured(string words, double x, double y, double width, double height) => new(new WholeEdgeStyle(Dashed: false, words), x, y, width, height);

    private static bool Overlap(WholePill a, WholePill b, double scale)
    {
        var (wa, ha) = WholePillPlacer.SizeOf(a.Style.Pill, scale);
        var (wb, hb) = WholePillPlacer.SizeOf(b.Style.Pill, scale);
        return Math.Abs(a.X - b.X) < (wa + wb) / 2 && Math.Abs(a.Y - b.Y) < (ha + hb) / 2;
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(0.66)]
    [InlineData(0.3)]
    public void Labels_that_start_on_the_same_point_are_placed_apart(double scale)
    {
        var placed = WholePillPlacer.Place([Pill("decided by", 100, 100, scale), Pill("happens on", 104, 101, scale), Pill("part of", 98, 99, scale)]);

        Assert.True(placed.Count >= 2);
        for (var i = 0; i < placed.Count; i++)
        {
            for (var j = i + 1; j < placed.Count; j++)
            {
                Assert.False(Overlap(placed[i], placed[j], scale), $"{placed[i].Style.Pill} lies on {placed[j].Style.Pill}");
            }
        }
    }

    [Fact]
    public void Labels_that_are_far_apart_stay_where_they_were()
    {
        var pills = new[] { Pill("decided by", 100, 100), Pill("part of", 900, 700) };

        var placed = WholePillPlacer.Place(pills);

        Assert.Equal(pills, placed);
    }

    [Fact]
    public void Labels_are_moved_apart_by_their_measured_size_not_the_estimate()
    {
        // Each is 60 x 40 as drawn; the estimate for these words is about 60 x 19 (#4677).
        var placed = WholePillPlacer.Place([Measured("part of", 100, 100, 60, 40), Measured("reads", 100, 100, 60, 40)]);

        Assert.Equal(2, placed.Count);
        Assert.True(Math.Abs(placed[0].Y - placed[1].Y) >= 40, string.Create(CultureInfo.InvariantCulture, $"the labels are {Math.Abs(placed[0].Y - placed[1].Y):0.#} px apart, they are 40 px high"));
    }

    [Fact]
    public void A_moved_label_keeps_off_an_obstacle_by_its_measured_height()
    {
        // The second label moves down by 40 to y 140 (120 to 160) and meets the strip on 125 to 145; it goes up instead (#4677).
        var strip = new WholeRect(0, 125, 400, 20);

        var placed = WholePillPlacer.Place([Measured("part of", 100, 100, 60, 40), Measured("reads", 100, 100, 60, 40)], [strip]);

        Assert.Equal(2, placed.Count);
        Assert.Equal(60, placed[1].Y, 3);
    }

    [Fact]
    public void The_layout_hands_the_placer_the_measured_size_of_each_label()
    {
        var geometry = WholeMapLayout.Place(WholeMapLayoutTests.Draft("nodes-small"));

        var pills = WholePillLayout.Place(geometry, geometry.Edges, focus: null, _ => (77, 23));

        Assert.NotEmpty(pills);
        Assert.All(pills, p => Assert.Equal((77.0, 23.0), (p.Width, p.Height)));
    }
}
