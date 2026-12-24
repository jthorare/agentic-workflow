using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>
/// The Context page's inspector scrolls (#4817): with a code node selected the Callers and Callees sections stack below the review, node and
/// sources cards, past the window's bottom edge at 1280 x 900, and nothing could reach them. Saved under frames/ as s4817-inspector-scroll.png
/// when AW_UI_FRAMES=1.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class ContextInspectorScrollFramesTests : FrameHost
{
    private const string ManagerFile = "code:src/tabs/TabManager.ts";

    [Fact]
    public Task A_tall_inspector_scrolls_so_the_callees_can_be_reached() => OnUi(async () =>
    {
        Server.CodeAnswer = RouteAnswer.Api("context-code", "edges-and-lexical");
        var (window, shell) = await Connected(width: 1280, height: 720);
        shell.GoTo(PageId.Context);
        Settle(window);
        shell.Context.AnchorText = (string)GoldenFiles.Node("context-lenses", "map-tabs")["anchor"]!["key"]!;
        await shell.Context.Submit(Token);
        await shell.Context.Select(ManagerFile, Token);
        await Until(window, () => Visible(window, "CodeHost") && shell.Context.Code.HasPanels, "the code panels never showed");
        Settle(window);

        var inspector = Named<Border>(window, "ContextInspector");
        var code = Named<Control>(window, "CodeHost");
        var callees = Named<Control>(window, "CalleesSection");
        var height = Math.Min(window.ClientSize.Height, BottomEdge(inspector, window));   // the inspector clips at its own bottom edge

        var before = BottomEdge(callees, window);
        Assert.True(
            before > height,
            string.Create(CultureInfo.InvariantCulture, $"the fixture does not overflow: the callees' bottom edge is {before:0} and the inspector shows down to {height:0}"));

        var scrollers = code.GetVisualAncestors().OfType<ScrollViewer>().Where(s => s.GetVisualAncestors().Contains(inspector)).ToList();
        Assert.True(
            scrollers.Count == 1,
            string.Create(CultureInfo.InvariantCulture, $"the inspector (bounds {inspector.Bounds}) has {scrollers.Count} ScrollViewer(s) around the code lens, want 1; the callees' bottom edge is {before:0} with the inspector showing down to {height:0}"));
        var scroller = scrollers[0];

        scroller.ScrollToEnd();
        Settle(window);
        Frame(window, "inspector-scroll", prefix: "s4817-");

        var after = BottomEdge(callees, window);
        Assert.True(
            after > 0 && after <= height,
            string.Create(CultureInfo.InvariantCulture, $"after ScrollToEnd (offset {scroller.Offset.Y:0}, extent {scroller.Extent.Height:0}, viewport {scroller.Viewport.Height:0}) the callees' bottom edge is {after:0}, the inspector shows down to {height:0}"));
    });

    private static double BottomEdge(Control control, Window window) =>
        control.TranslatePoint(new Point(x: 0, y: control.Bounds.Height), window)!.Value.Y;
}
