using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;
using Aw.Sindri.Ui.Views.Context.Whole;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>
/// Issues 4633 and 4788, in the rendered window: on a map with one column of 59 code cards (60 items in all: one more and the overview turns into feature tiles, WholeDrillIn.TileOverviewAbove), a search for the lowest card, which has a far neighbour linked in another column, leaves the camera exactly on the zoom box (a card box, not out to the
/// column headings or the neighbour), the card is on the stage, and the column's heading is on the stage too, stuck to the top of it. Saved under frames/ as
/// whole-low-hit-*.png when AW_UI_FRAMES=1, before the checks.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class WholeMapLowHitFramesTests : FrameHost
{
    private const string Hit = "code:f058";
    private const string TallArea = "feature:tall";
    private const string NeighbourArea = "area:unassigned";
    private const double Inflate = 24;   // what WholeMapView.OnZoomRequested adds per side
    private const double Slack = 0.5;    // half a pixel of rounding in the transform

    private static RouteAnswer Tall()
    {
        var golden = GoldenFiles.Node("context-whole", "nodes-small");
        golden["areas"] = new JsonArray(Area(TallArea, "Tall", 59, unassigned: false), Area(NeighbourArea, "Neighbour", 1, unassigned: true));
        golden["areaEdges"] = new JsonArray();
        golden["nodes"] = new JsonArray([.. Enumerable.Range(0, 59).Select(i => Node(string.Create(CultureInfo.InvariantCulture, $"code:f{i:000}"), string.Create(CultureInfo.InvariantCulture, $"Code {i:000}"), "code", TallArea)), Node("feature:next", "Next", "feature", NeighbourArea)]);
        golden["edges"] = new JsonArray(Edge(Hit, "feature:next", "part-of"));
        golden["counts"] = new JsonObject { ["nodes"] = 60, ["edges"] = 1, ["byKind"] = new JsonObject { ["code"] = 59, ["feature"] = 1 } };
        return new RouteAnswer(HttpStatusCode.OK, golden.ToJsonString());
    }

    private static JsonObject Area(string key, string label, int members, bool unassigned) =>
        new() { ["key"] = key, ["label"] = label, ["trust"] = "trusted", ["members"] = members, ["byKind"] = new JsonObject(), ["unassigned"] = unassigned };

    private static JsonObject Edge(string from, string to, string type) =>
        new()
        {
            ["from"] = from,
            ["to"] = to,
            ["type"] = type,
            ["link"] = "edge:low",
            ["provenance"] = "human",
            ["confidence"] = 1,
            ["confirmed"] = true,
        };

    private static JsonObject Node(string key, string label, string kind, string area) =>
        new()
        {
            ["key"] = key,
            ["label"] = label,
            ["kind"] = kind,
            ["area"] = area,
            ["alsoIn"] = new JsonArray(),
            ["trust"] = "trusted",
            ["provenance"] = "human",
            ["confidence"] = 1,
            ["confirmed"] = true,
            ["repo"] = "aw-split-panes",
        };

    private static void Rest(Window window, WholeMapView whole)
    {
        Settle(window);
        whole.Canvas.Settle();
        Settle(window);
    }

    // A rectangle of the world on the stage, through the world's real render transform.
    private static Rect OnStage(WholeMapCanvas world, Control stage, Rect inWorld) =>
        new(world.TranslatePoint(inWorld.TopLeft, stage)!.Value, world.TranslatePoint(inWorld.BottomRight, stage)!.Value);

    [Fact]
    public Task A_search_with_a_far_neighbour_keeps_the_camera_on_the_zoom_box_with_card_and_heading_on_the_stage() => OnUi(async () =>
    {
        var tall = Tall();
        Server.WholeMapAnswer = q => q is { Area: null, Concept: null, Draft: false } ? tall : ContextAnswers.WholeMap(q);
        Server.LensesAnswer = _ => RouteAnswer.Api("context-lenses", "map-tabs");
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Context);
        await Until(window, () => shell.Context.ShowWhole && window.GetVisualDescendants().OfType<WholeMapView>().Any(v => v.Canvas.Bounds.Width > 0), "the whole map never drew");
        var whole = Named<WholeMapView>(window, "WholeMap");
        Rest(window, whole);
        Assert.Equal(60, shell.Context.Whole.Geometry?.Nodes.Count ?? 0);
        shell.Context.MapSearch = new ByLabel(shell.Context.Whole);

        shell.Context.AnchorText = "Code 058";
        await shell.Context.Submit(Token);
        await Until(window, () => shell.Context.Whole.SearchActive && shell.Context.Whole.Shown is { } shown && shown.Nodes.Count < 60, "the search never filtered the map");
        Rest(window, whole);
        Frame(window, "low-hit-1280", "whole-");

        var world = Named<WholeMapCanvas>(window, "WholeWorld");
        var stage = whole.Canvas;
        var card = world.Map!.Shown!.Nodes.Single(n => n.Key == Hit).Rect;
        var box = WholeMapFilter.BoxAround(world.Map.Shown, [card]);   // the box the search zooms to: the hit card high, the hit column wide (issue 4633)
        var want = ZoomView.Fit(stage.FitStage, new Rect(box.X - Inflate, box.Y - Inflate, box.Width + (2 * Inflate), box.Height + (2 * Inflate)), new ZoomRange(stage.MinZoom, stage.MaxZoom));
        var numbers = string.Create(CultureInfo.InvariantCulture, $"stage {stage.Bounds.Width:0.#} x {stage.Bounds.Height:0.#}, scale {stage.View.Scale:0.###} (the zoom box gives {want.Scale:0.###}), origin {stage.View.X:0.#},{stage.View.Y:0.#}");
        var inside = new Rect(stage.Bounds.Size).Inflate(Slack);

        Assert.True(Math.Abs(stage.View.Scale - want.Scale) < 0.001, "the zoom is not the zoom box's: " + numbers);
        Assert.True(Math.Abs(stage.View.X - want.X) <= Slack, "the origin x is not the zoom box's: " + numbers);
        Assert.True(Math.Abs(stage.View.Y - want.Y) <= Slack, "the origin y is not the zoom box's: " + numbers);
        var cardOnStage = OnStage(world, stage, new Rect(card.X, card.Y, card.Width, card.Height));
        Assert.True(inside.Contains(cardOnStage), $"the hit card {cardOnStage} is off the stage: {numbers}");
        var column = world.Map.Shown.Columns.Single(c => c.Key == TallArea);
        var strip = OnStage(world, stage, world.HeadingStrip(column));
        Assert.True(inside.Contains(strip), $"the heading of {column.Label} {strip} is off the stage: {numbers}");
    });

    // Issue 4791: the same low hit; the heading's backing spans the lane and the code band's title sticks right under the heading, both on the stage.
    [Fact]
    public Task The_stuck_heading_spans_the_lane_and_the_band_title_sticks_under_it() => OnUi(async () =>
    {
        var tall = Tall();
        Server.WholeMapAnswer = q => q is { Area: null, Concept: null, Draft: false } ? tall : ContextAnswers.WholeMap(q);
        Server.LensesAnswer = _ => RouteAnswer.Api("context-lenses", "map-tabs");
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Context);
        await Until(window, () => shell.Context.ShowWhole && window.GetVisualDescendants().OfType<WholeMapView>().Any(v => v.Canvas.Bounds.Width > 0), "the whole map never drew");
        var whole = Named<WholeMapView>(window, "WholeMap");
        Rest(window, whole);
        shell.Context.MapSearch = new ByLabel(shell.Context.Whole);
        shell.Context.AnchorText = "Code 058";
        await shell.Context.Submit(Token);
        await Until(window, () => shell.Context.Whole.SearchActive && shell.Context.Whole.Shown is { } shown && shown.Nodes.Count < 60, "the search never filtered the map");
        Rest(window, whole);
        Frame(window, "stuck-band", "whole-");

        var world = Named<WholeMapCanvas>(window, "WholeWorld");
        var stage = whole.Canvas;
        var shownMap = world.Map!.Shown!;
        var column = shownMap.Columns.Single(c => c.Key == TallArea);
        var band = shownMap.Bands.Single(b => b.Band == WholeBand.Code);
        var inside = new Rect(stage.Bounds.Size).Inflate(Slack);

        var strip = world.HeadingStrip(column);
        var title = world.StuckBandTitle(band);
        Assert.True(title is not null, $"no band title is stuck under the heading {strip}");
        var titleRow = title.GetValueOrDefault();
        var backing = world.StuckBacking(column);
        Assert.True(inside.Contains(OnStage(world, stage, strip)), $"the heading strip {strip} is off the stage");
        // The row is as wide as the world, so at this zoom the stage clips its right end: its rows and its label start are what must show.
        var titleOnStage = OnStage(world, stage, titleRow);
        Assert.True(titleOnStage.Top >= inside.Top && titleOnStage.Bottom <= inside.Bottom && titleOnStage.Left >= inside.Left && titleOnStage.Left < inside.Right, $"the band title row {titleOnStage} does not start on the stage {inside}");
        Assert.True(Math.Abs(titleRow.Y - strip.Bottom) < Slack, $"the band title row {titleRow} is not right under the strip {strip}");
        Assert.True(Math.Abs(backing.X) < Slack && Math.Abs(backing.Width - shownMap.World.Width) < Slack, string.Create(CultureInfo.InvariantCulture, $"the backing {backing} does not span the lane (0 .. {shownMap.World.Width})"));
        Assert.True(Math.Abs(backing.Y - strip.Y) < Slack, $"the backing {backing} is not on the strip's rows {strip}");
    });

    private sealed class ByLabel(WholeMapViewModel whole) : IMapSearch
    {
        public Task<IReadOnlyList<MapSearchHit>> Search(string query, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MapSearchHit>>([.. (whole.Geometry?.Nodes ?? []).Where(n => n.Label.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)).Select(n => new MapSearchHit(n.Key, n.Kind, n.Label, Area: null))]);
    }
}
