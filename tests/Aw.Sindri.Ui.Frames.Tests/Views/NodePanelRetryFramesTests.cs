using System.Net;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Views.Context.Whole;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>
/// A failed node panel on the whole map offers Retry (#3060): the button shows and is enabled, and a click reads the same node again and leaves the failed state.
/// Saved under frames/ as s3060-node-retry.png when AW_UI_FRAMES=1, before the click.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class NodePanelRetryFramesTests : FrameHost
{
    [Fact]
    public Task A_failed_node_panel_Retry_reads_the_node_again_and_leaves_the_failed_state() => OnUi(async () =>
    {
        Server.WholeMapAnswer = q => q.Area is null ? new(HttpStatusCode.OK, GoldenFiles.Api("context-whole", "nodes-small")) : ContextAnswers.WholeMap(q);
        Server.NodeAnswer = new RouteAnswer(HttpStatusCode.NotFound, string.Empty);
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Context);
        await Until(window, () => shell.Context.ShowWhole && window.GetVisualDescendants().OfType<WholeMapView>().Any(v => v.Canvas.Bounds.Width > 0));
        Settle(window);
        var map = shell.Context.Whole;
        var node = map.Geometry!.Edges.Select(e => map.Geometry.Nodes.First(n => n.Key == e.From)).First();

        map.PointerClicked(node.Rect.CenterX, node.Rect.CenterY);
        await Until(window, () => map.Panel.IsFailed && Visible(window, "WholeNodeRetry"), "the panel never showed the failed state with Retry");
        var reads = Server.ContextLog.Count(static e => e.StartsWith("node:", StringComparison.Ordinal));
        var retry = Named<Button>(window, "WholeNodeRetry");
        Frame(window, "s3060-node-retry", prefix: "");

        Assert.True(retry.IsEnabled);
        Assert.True(Visible(window, "WholeNodeFailed"));

        Server.NodeAnswer = RouteAnswer.Api("context-node", "tab-manager");
        retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => !map.Panel.IsFailed && !map.Panel.IsLoading, "the panel stayed failed after Retry");

        Assert.Equal(reads + 1, Server.ContextLog.Count(static e => e.StartsWith("node:", StringComparison.Ordinal)));
        Assert.False(Visible(window, "WholeNodeRetry"));
        Assert.False(Visible(window, "WholeNodeFailed"));
    });
}
