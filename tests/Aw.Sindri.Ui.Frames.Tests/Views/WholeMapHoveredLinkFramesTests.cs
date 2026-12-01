using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Context.Whole;
using Aw.Sindri.Ui.Views.Context.Whole;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>
/// #4677: on an opened area the first-row link RouteA to TableA is drawn behind PayRequest. Hovering the line outside any node names the link's word in the tooltip
/// ("RouteA reads TableA"), and the hovered line is drawn again over the nodes it passes, so the eye follows it across PayRequest.
/// The pixel check needs real drawing, so it looks only when AW_UI_FRAMES=1 (the headless runner renders no pixels otherwise).
/// </summary>
[Lane(TestLane.Integration)]
public sealed class WholeMapHoveredLinkFramesTests : FrameHost
{
    private static JsonObject Node(string label, string kind) =>
        new()
        {
            ["key"] = $"code:{label}",
            ["label"] = label,
            ["kind"] = kind,
            ["area"] = ContextAnswers.OpenArea,
            ["alsoIn"] = new JsonArray(),
            ["trust"] = "trusted",
            ["provenance"] = "deterministic",
            ["confidence"] = 1,
            ["confirmed"] = true,
            ["repo"] = "aw-split-panes",
        };

    private static RouteAnswer Area()
    {
        var golden = GoldenFiles.Node("context-whole", "area-open");
        golden["nodes"] = new JsonArray(Node("RouteA", "route"), Node("PayRequest", "code"), Node("RefundEligibilityApprovalService", "code"), Node("TableA", "table"));
        golden["edges"] = new JsonArray(new JsonObject
        {
            ["from"] = "code:RouteA",
            ["to"] = "code:TableA",
            ["type"] = "reads",
            ["link"] = "edge:route-table",
            ["provenance"] = "deterministic",
            ["confidence"] = 1,
            ["confirmed"] = true,
        });
        golden["area"]!["counts"] = new JsonObject { ["nodes"] = 4, ["edges"] = 1, ["byKind"] = new JsonObject { ["route"] = 1, ["code"] = 2, ["table"] = 1 } };
        return new RouteAnswer(HttpStatusCode.OK, golden.ToJsonString());
    }

    private static Point OnLine(PlacedEdge edge, double x)
    {
        Assert.NotEqual(edge.X1, edge.X2);
        var t = (x - edge.X1) / (edge.X2 - edge.X1);
        return new Point(x, edge.Y1 + (t * (edge.Y2 - edge.Y1)));
    }

    // True when a pixel within one pixel of the point is the colour (blue, green and red as stored, or the reverse), give or take AA.
    private static bool Painted(WriteableBitmapPixels frame, Point at, Color colour)
    {
        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                var (a, b, c) = frame.At((int)Math.Round(at.X, MidpointRounding.ToEven) + dx, (int)Math.Round(at.Y, MidpointRounding.ToEven) + dy);
                var (r, g, bl) = frame.Bgra ? (c, b, a) : (a, b, c);
                if (Math.Abs(r - colour.R) + Math.Abs(g - colour.G) + Math.Abs(bl - colour.B) <= 6)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // A point of the line outside every node: a pointer on a node hovers the node, not the link.
    private static Point FreePoint(PlacedEdge edge, IEnumerable<PlacedNode> nodes) =>
        Enumerable.Range(0, 200).Select(i => OnLine(edge, edge.X1 + ((edge.X2 - edge.X1) * i / 200d)))
            .First(p => !nodes.Any(n => p.X >= n.Rect.X - 6 && p.X <= n.Rect.Right + 6 && p.Y >= n.Rect.Y - 6 && p.Y <= n.Rect.Bottom + 6));

    private static WriteableBitmapPixels ReadPixels(WriteableBitmap frame)
    {
        using var locked = frame.Lock();
        var bytes = new byte[locked.RowBytes * locked.Size.Height];
        Marshal.Copy(locked.Address, bytes, 0, bytes.Length);
        return new WriteableBitmapPixels(bytes, locked.RowBytes, locked.Format == PixelFormat.Bgra8888);
    }

    private sealed record WriteableBitmapPixels(byte[] Bytes, int RowBytes, bool Bgra)
    {
        public (byte, byte, byte) At(int x, int y) => (Bytes[(y * RowBytes) + (x * 4)], Bytes[(y * RowBytes) + (x * 4) + 1], Bytes[(y * RowBytes) + (x * 4) + 2]);
    }

    // The rendered frame holds the wire colour on the line inside the node it passes.
    private void AssertDrawnOver(Window window, WholeMapView whole, WholeMapCanvas canvas, Point through)
    {
        Settle(window);
        using var frame = window.CaptureRenderedFrame();
        if (frame is null)
        {
            return;
        }

        var pixels = ReadPixels(frame);
        Assert.True(canvas.TryFindResource("Brush.WireHi", canvas.ActualThemeVariant, out var brush) && brush is ISolidColorBrush);
        var wire = ((ISolidColorBrush)brush!).Color; // why: TryFindResource returned true in the line above.
        var inside = whole.World.TranslatePoint(through, window)!.Value; // why: the world is attached to the window, so the point translates.

        Assert.True(Painted(pixels, inside, wire), "the hovered link is hidden behind PayRequest: its line is not drawn over the node");
    }

    [Fact]
    public Task A_hovered_link_names_its_word_and_is_drawn_over_the_node_it_passes() => OnUi(async () =>
    {
        var area = Area();
        Server.WholeMapAnswer = q => q.Area is not null ? area : ContextAnswers.WholeMap(q);
        var (window, shell) = await Connected(width: 1440, height: 900);
        shell.GoTo(PageId.Context);
        await Until(window, () => shell.Context.ShowWhole);
        Settle(window);
        await shell.Context.OpenWholeArea(ContextAnswers.OpenArea, Token);
        await Until(window, () => shell.Context.Whole.Geometry is { IsAreaCanvas: true } && window.GetVisualDescendants().OfType<WholeMapView>().Any(v => v.Canvas.Bounds.Width > 0));
        Settle(window);
        var whole = Named<WholeMapView>(window, "WholeMap");
        whole.Canvas.SetView(ZoomView.Identity);
        Settle(window);
        whole.Canvas.Settle();

        var geometry = shell.Context.Whole.Shown!; // why: the area canvas was awaited above, so a geometry is shown.
        var edge = Assert.Single(geometry.Edges);
        var request = geometry.Nodes.Single(n => string.Equals(n.Label, "PayRequest", StringComparison.Ordinal)).Rect;
        var through = OnLine(edge, request.CenterX);
        Assert.True(through.Y > request.Y && through.Y < request.Bottom, $"the line does not cross PayRequest at {through} ({request})");

        var free = FreePoint(edge, geometry.Nodes);
        var canvas = Named<WholeMapCanvas>(window, "WholeWorld");
        window.MouseMove(whole.World.TranslatePoint(free, window)!.Value); // why: the world is attached to the window, so the point translates.
        await Until(window, () => ToolTip.GetTip(canvas) is string);

        Assert.Equal("RouteA reads TableA", ToolTip.GetTip(canvas));

        AssertDrawnOver(window, whole, canvas, through);
    });
}
