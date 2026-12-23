using Aw.Kernel.Testing;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>A run's graph is as tall as its steps need, up to the height the window leaves it (issue 5901).</summary>
[Lane(TestLane.Unit)]
public sealed class GraphNeededHeightTests
{
    [Fact]
    public async Task A_short_graph_needs_less_than_the_window_leaves()
    {
        var graph = await ChainGraph.Of(2);

        var height = graph.NeededHeight(width: 1440, maxHeight: 784, textScale: 1);

        Assert.InRange(height, 100, 320);
    }

    [Fact]
    public async Task A_long_graph_takes_all_the_window_leaves_and_no_more()
    {
        var graph = await ChainGraph.Of(40);

        Assert.Equal(784, graph.NeededHeight(width: 1440, maxHeight: 784, textScale: 1));
    }
}
