using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Context.Whole;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>
/// Issues 4610 and 4633, in the rendered window: after a search filters the whole map, and after a zoom on an answer, the heading strip of every drawn column
/// ("Tab groups", "Not linked to a feature yet") is fully inside the map's stage. The strip is taken from world to stage coordinates through the
/// transform the stage really applies to the world, so a camera box that starts under the headings fails here.
/// Saved under frames/ as whole-search-headings-*.png and whole-zoom-headings-*.png when AW_UI_FRAMES=1, before the checks.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class WholeMapSearchHeadingsFramesTests : FrameHost
{
    private const int WholeCount = 14;   // the nodes-small golden: 14 items
    private const double Slack = 0.5;    // half a pixel of rounding in the transform

    // The 14-item whole map on the stage, as WholeMapLaneHeadingFramesTests opens it.
    private async Task<(Window Window, ShellViewModel Shell, WholeMapView Whole)> Open()
    {
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Context);
        await Until(window, () => shell.Context.ShowWhole && window.GetVisualDescendants().OfType<WholeMapView>().Any(v => v.Canvas.Bounds.Width > 0), "the whole map never drew");
        var whole = Named<WholeMapView>(window, "WholeMap");
        Rest(window, whole);
        return (window, shell, whole);
    }

    // Layout done and the camera where its transition was going.
    private static void Rest(Window window, WholeMapView whole)
    {
        Settle(window);
        whole.Canvas.Settle();
        Settle(window);
    }

    // One line per drawn column whose heading strip is not fully inside the stage, with the numbers; empty when all are inside.
    private static List<string> Cut(Window window, WholeMapView whole)
    {
        var world = Named<WholeMapCanvas>(window, "WholeWorld");
        var stage = whole.Canvas;
        var columns = world.Map!.Shown!.Columns;
        Assert.NotEmpty(columns);
        // A column off to the side is not on screen, so its heading is not drawn: only the columns the stage shows have one to check.
        return [.. columns.Where(c => world.Viewport.Intersects(new Rect(c.Rect.X, c.Rect.Y, c.Rect.Width, c.Rect.Height))).Select(c => Outside(c, world, stage)).Where(line => line.Length > 0)];
    }

    // The heading strip as the canvas draws it now (#4633: stuck to the top of the stage while its column runs past) on the stage, through the world's real render transform.
    private static string Outside(AreaColumn column, WholeMapCanvas world, Control stage)
    {
        var drawn = world.HeadingStrip(column);
        var topLeft = world.TranslatePoint(drawn.TopLeft, stage)!.Value;
        var bottomRight = world.TranslatePoint(drawn.BottomRight, stage)!.Value;
        var strip = new Rect(topLeft, bottomRight);
        var inside = new Rect(stage.Bounds.Size).Inflate(Slack).Contains(strip);
        return inside ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"{column.Label}: strip {strip.Left:0.#},{strip.Top:0.#} to {strip.Right:0.#},{strip.Bottom:0.#}");
    }

    private static string Numbers(WholeMapView whole) =>
        string.Create(CultureInfo.InvariantCulture, $"stage {whole.Canvas.Bounds.Width:0.#} x {whole.Canvas.Bounds.Height:0.#}, scale {whole.Canvas.View.Scale:0.###}, origin {whole.Canvas.View.X:0.#},{whole.Canvas.View.Y:0.#}");

    [Fact]
    public Task A_search_keeps_every_column_heading_inside_the_map() => OnUi(async () =>
    {
        Server.LensesAnswer = _ => RouteAnswer.Api("context-lenses", "map-tabs");   // the lens read answers for the typed label, so the search reaches the whole map
        var (window, shell, whole) = await Open();
        Assert.Equal(WholeCount, shell.Context.Whole.Shown?.Nodes.Count ?? 0);
        shell.Context.MapSearch = new ByLabel(shell.Context.Whole);   // the items whose label holds the typed words: "Tab groups" is one feature

        shell.Context.AnchorText = "Tab groups";
        await shell.Context.Submit(Token);
        await Until(window, () => shell.Context.Whole.SearchActive && shell.Context.Whole.Shown is { } shown && shown.Nodes.Count < WholeCount, "the search never filtered the map");
        Rest(window, whole);
        Frame(window, "search-headings-1280", "whole-");

        Assert.True(Visible(window, "WholeMap"));
        var cut = string.Join("; ", Cut(window, whole));
        Assert.True(cut.Length == 0, $"after the search a column heading is not fully inside the map ({Numbers(whole)}): {cut}");
    });

    [Fact]
    public Task A_zoom_on_an_answer_keeps_every_column_heading_inside_the_map() => OnUi(async () =>
    {
        var (window, shell, whole) = await Open();
        var lowest = shell.Context.Whole.Geometry!.Nodes.MaxBy(n => n.Rect.Y)!;   // the card furthest below the headings: the box round it alone starts under them

        Assert.True(shell.Context.Whole.Zoom([lowest.Key]));   // what a question's answer does: the map asks the stage to ease to the box
        Rest(window, whole);
        Frame(window, "zoom-headings-1280", "whole-");

        Assert.True(shell.Context.Whole.IsZoomed);
        Assert.True(Visible(window, "WholeMap"));
        var cut = string.Join("; ", Cut(window, whole));
        Assert.True(cut.Length == 0, $"after the zoom on {lowest.Label} a column heading is not fully inside the map ({Numbers(whole)}): {cut}");
    });

    private sealed class ByLabel(WholeMapViewModel whole) : IMapSearch
    {
        public Task<IReadOnlyList<MapSearchHit>> Search(string query, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MapSearchHit>>([.. (whole.Geometry?.Nodes ?? []).Where(n => n.Label.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)).Select(n => new MapSearchHit(n.Key, n.Kind, n.Label, Area: null))]);
    }
}
