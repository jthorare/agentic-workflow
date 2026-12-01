using System.Net;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Context.Whole;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>An opened concept's Map tab (#4830): the server's cut map is drawn as a canvas under the tab row, with the cut said in one line over it, and the tab row stays.</summary>
[Lane(TestLane.Integration)]
public sealed class ConceptMapFramesTests : FrameHost
{
    private const string ConceptId = "concept:staffing";
    private const string MapTab = "map";

    private static readonly (string Key, string Label)[] _nodes =
    [
        ("record:why-goal", "Goal record"), ("decision:why-swaps", "Why swaps"), ("feature:swaps", "Swaps"), ("surface:swap-board", "Swap board"),
        ("action:offer-shift", "Offer a shift"), ("code:swaps.cs", "SwapService"), ("code:board.cs", "BoardView"), ("code:offer.cs", "OfferHandler"),
    ];

    private static JsonObject Node(string key, string label) => new()
    {
        ["key"] = key,
        ["label"] = label,
        ["kind"] = key[..key.IndexOf(':', StringComparison.Ordinal)],
        ["area"] = "feature:swaps",
        ["alsoIn"] = new JsonArray(),
        ["trust"] = "trusted",
        ["provenance"] = "human",
        ["confidence"] = 1,
        ["confirmed"] = true,
        ["repo"] = "aw-split-panes",
    };

    private static JsonObject Edge(string from, string to) => new()
    {
        ["from"] = from,
        ["to"] = to,
        ["type"] = "implements",
        ["link"] = $"edge:{from}>{to}",
        ["provenance"] = "human",
        ["confidence"] = 1,
        ["confirmed"] = true,
    };

    // The concept-open golden shaped as the list (code rows, no edges) or as the cut map (every node, its links, and the cut).
    private static RouteAnswer Concept(bool map)
    {
        var golden = GoldenFiles.Node("context-whole", "concept-open");
        var nodes = map ? _nodes : [.. _nodes.Where(n => n.Key.StartsWith("code:", StringComparison.Ordinal))];
        golden["nodes"] = new JsonArray([.. nodes.Select(n => (JsonNode)Node(n.Key, n.Label))]);
        JsonArray edges = map
            ? new JsonArray(Edge("surface:swap-board", "feature:swaps"), Edge("action:offer-shift", "surface:swap-board"), Edge("code:swaps.cs", "feature:swaps"), Edge("decision:why-swaps", "feature:swaps"))
            : [];
        golden["edges"] = edges;
        golden["counts"] = new JsonObject { ["nodes"] = nodes.Length, ["edges"] = map ? 4 : 0, ["byKind"] = new JsonObject() };
        if (map)
        {
            golden["conceptMap"] = new JsonObject { ["cap"] = 40, ["nodes"] = 2147, ["edges"] = 5000 };
        }
        else
        {
            golden["conceptList"] = new JsonObject { ["tab"] = "all", ["page"] = 1, ["pages"] = 1, ["items"] = 10, ["code"] = 3, ["features"] = 3, ["records"] = 2 };
        }

        return new RouteAnswer(HttpStatusCode.OK, golden.ToJsonString());
    }

    private async Task<(ShellWindow Window, ShellViewModel Shell)> Opened(Func<Aw.Sindri.Ui.Api.Context.WholeMapQuery, RouteAnswer>? answer = null)
    {
        Server.WholeMapAnswer = answer ?? (q => q.Concept is null ? ContextAnswers.WholeMap(q) : Concept(map: string.Equals(q.ConceptTab, MapTab, StringComparison.Ordinal)));
        var (window, shell) = await Connected(width: 1440, height: 900);
        shell.GoTo(PageId.Context);
        await Until(window, () => shell.Context.ShowWhole || shell.Context.ShowConcepts);
        Settle(window);

        await shell.Context.OpenConcept(ConceptId, Token);
        await Until(window, () => shell.Context.Whole.IsConceptList && window.GetVisualDescendants().OfType<WholeMapView>().Any(v => v.Bounds.Width > 0));
        Settle(window);
        return (window, shell);
    }

    private static async Task ChooseMap(ShellWindow window, ShellViewModel shell)
    {
        shell.Context.Whole.ChooseTab(MapTab);
        await Until(window, () => shell.Context.Whole.ShowConceptMap);
        Settle(window);
    }

    private static WholeMapCanvas Drawn(ShellWindow window) => Named<WholeMapCanvas>(window, "WholeConceptMapWorld");

    [Fact]
    public Task The_Map_tab_draws_the_canvas_under_the_tab_row() => OnUi(async () =>
    {
        var (window, shell) = await Opened();
        await ChooseMap(window, shell);
        await Until(window, () => shell.Context.Whole.ConceptMapGeometry is { Nodes.Count: > 0 } && Drawn(window).Bounds.Width > 0);

        var geometry = shell.Context.Whole.ConceptMapGeometry!;
        Assert.Equal(_nodes.Length, geometry.Nodes.Count);
        Assert.True(Visible(window, "WholeConceptMapWorld"));
        Assert.False(Visible(window, "WholeListBody"));
        var tabs = Named<Control>(window, "WholeConceptTabs");
        var canvas = Named<Control>(window, "WholeConceptMapCanvas");
        Assert.True(canvas.TranslatePoint(default, window)!.Value.Y >= tabs.TranslatePoint(new Point(0, tabs.Bounds.Height), window)!.Value.Y, "the canvas starts under the tab row");
        Frame(window, "concept-map-tab-1440", "w6-");
    });

    [Fact]
    public Task The_cut_line_shows_over_the_canvas() => OnUi(async () =>
    {
        var (window, shell) = await Opened();
        await ChooseMap(window, shell);

        Assert.True(Visible(window, "WholeConceptMapCut"));
        var text = Named<TextBlock>(window, "WholeConceptMapCut").Text;
        Assert.Equal(shell.Context.Whole.ConceptMapText, text);
        Assert.Contains("40", text, StringComparison.Ordinal);
        Assert.Contains("2,147", text, StringComparison.Ordinal);
    });

    [Fact]
    public Task A_click_on_a_drawn_node_opens_its_panel() => OnUi(async () =>
    {
        var (window, shell) = await Opened();
        await ChooseMap(window, shell);
        await Until(window, () => shell.Context.Whole.ConceptMapGeometry is { Nodes.Count: > 0 } && Drawn(window).Bounds.Width > 0);

        var node = shell.Context.Whole.ConceptMapGeometry!.Nodes.Single(n => string.Equals(n.Key, "feature:swaps", StringComparison.Ordinal));
        var centre = new Point(node.Rect.X + (node.Rect.Width / 2), node.Rect.Y + (node.Rect.Height / 2));
        var world = Drawn(window);
        Assert.Equal(node.Key, world.KeyAt(centre));
        world.Click(centre);
        Settle(window);

        Assert.True(shell.Context.Whole.Panel.IsOpen);
        Assert.Equal(node.Key, shell.Context.Whole.Panel.Key);
        Assert.True(Visible(window, "WholeNodePanel"));
    });

    [Fact]
    public Task The_tab_row_still_shows_every_tab() => OnUi(async () =>
    {
        var (window, shell) = await Opened();
        var before = shell.Context.Whole.ConceptTabs.Select(t => t.Key).ToList();
        await ChooseMap(window, shell);

        Assert.True(Visible(window, "WholeConceptTabs"));
        Assert.Equal(before.Count, shell.Context.Whole.ConceptTabs.Count);
        Assert.Contains(MapTab, shell.Context.Whole.ConceptTabs.Select(t => t.Key), StringComparer.Ordinal);
        Assert.Contains(shell.Context.Whole.ConceptTabs, t => t.IsSelected && string.Equals(t.Key, MapTab, StringComparison.Ordinal));
    });

    [Fact]
    public Task The_failure_line_shows_with_Try_again() => OnUi(async () =>
    {
        var failing = true;
        var (window, shell) = await Opened(q => q.Concept is null ? ContextAnswers.WholeMap(q)
            : string.Equals(q.ConceptTab, MapTab, StringComparison.Ordinal) && failing ? RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-CONTEXT-900", "The map could not be cut.")
            : Concept(map: string.Equals(q.ConceptTab, MapTab, StringComparison.Ordinal)));
        shell.Context.Whole.ChooseTab(MapTab);
        await Until(window, () => Visible(window, "WholeConceptMapFailed"));

        Assert.True(Visible(window, "WholeConceptMapRetry"));
        Assert.False(Visible(window, "WholeConceptMapWorld"));
        failing = false;
        Named<Button>(window, "WholeConceptMapRetry").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => shell.Context.Whole.ConceptMapGeometry is { Nodes.Count: > 0 } && Visible(window, "WholeConceptMapWorld"));
        Assert.False(Visible(window, "WholeConceptMapFailed"));
    });

    [Fact]
    public Task The_loading_line_shows_before_the_layout_is_done() => OnUi(async () =>
    {
        var (window, shell) = await Opened();
        var gate = new TaskCompletionSource();
        Server.WholeMapGate = gate;
        shell.Context.Whole.ChooseTab(MapTab);
        await Until(window, () => Visible(window, "WholeConceptMapLoading"));

        Assert.True(Visible(window, "WholeConceptTabs"));
        Assert.False(Visible(window, "WholeConceptMapWorld"));
        gate.SetResult();
        await Until(window, () => shell.Context.Whole.ConceptMapGeometry is { Nodes.Count: > 0 });
        Assert.False(Visible(window, "WholeConceptMapLoading"));
    });

    [Fact]
    public Task The_empty_line_shows_when_the_server_cut_nothing() => OnUi(async () =>
    {
        var (window, shell) = await Opened(q => q.Concept is null ? ContextAnswers.WholeMap(q)
            : string.Equals(q.ConceptTab, MapTab, StringComparison.Ordinal) ? Empty()
            : Concept(map: false));
        shell.Context.Whole.ChooseTab(MapTab);
        await Until(window, () => Visible(window, "WholeConceptMapEmpty"));

        Assert.Equal(Aw.Sindri.Ui.ViewModels.Context.Whole.WholeMapViewModel.ConceptMapEmptyText, Named<TextBlock>(window, "WholeConceptMapEmpty").Text);
        Assert.False(Visible(window, "WholeConceptMapWorld"));
        Assert.True(Visible(window, "WholeConceptTabs"));
    });

    // The map answer of a concept whose cut holds no node.
    private static RouteAnswer Empty()
    {
        var golden = GoldenFiles.Node("context-whole", "concept-open");
        golden["nodes"] = new JsonArray();
        golden["edges"] = new JsonArray();
        golden["counts"] = new JsonObject { ["nodes"] = 0, ["edges"] = 0, ["byKind"] = new JsonObject() };
        golden["conceptMap"] = new JsonObject { ["cap"] = 40, ["nodes"] = 0, ["edges"] = 0 };
        return new RouteAnswer(HttpStatusCode.OK, golden.ToJsonString());
    }
}
